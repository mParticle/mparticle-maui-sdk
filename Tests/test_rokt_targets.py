"""Unit tests for the mParticle.Maui.Kits.Rokt iOS .targets strip rules."""

import pathlib
import re
import subprocess
import unittest
import xml.etree.ElementTree as ET


REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
ROKT_DIR = REPO_ROOT / "Kits" / "rokt" / "Sdk" / "MParticle.Maui.Rokt"
PAYMENTS_DIR = REPO_ROOT / "Kits" / "rokt" / "Sdk" / "MParticle.Maui.Rokt.Payments"
ROKT_CSPROJ = ROKT_DIR / "mParticle.Maui.Kits.Rokt.csproj"
ROKT_TARGETS = ROKT_DIR / "build" / "mParticle.Maui.Kits.Rokt.targets"
PAYMENTS_TARGETS = PAYMENTS_DIR / "build" / "mParticle.Maui.Kits.Rokt.Payments.targets"
CORE_PACKAGE_SWIFT = (
    REPO_ROOT / "Sdk" / "MParticle.Maui.Sdk" / "macios" / "native" / "mParticleSPM" / "Package.swift"
)


def _strip_ns(tag):
    return tag.split("}", 1)[-1]


def _extract_removed_filenames(target_elem):
    removed = set()
    for item_group in target_elem:
        if _strip_ns(item_group.tag) != "ItemGroup":
            continue
        if item_group.attrib.get("Condition"):
            raise AssertionError(
                f"Unexpected ItemGroup Condition inside target: {item_group.attrib['Condition']}"
            )
        for child in item_group:
            if _strip_ns(child.tag) != "_FrameworkNativeReference":
                continue
            if child.attrib.get("Remove") != "@(_FrameworkNativeReference)":
                continue
            cond = child.attrib.get("Condition", "").strip()
            clauses = re.split(r"\s+Or\s+", cond, flags=re.IGNORECASE)
            if not cond or not clauses:
                raise AssertionError(f"Expected explicit Filename condition, got: {cond!r}")
            for clause in clauses:
                match = re.fullmatch(
                    r"['\"]%\(Filename\)['\"]\s*==\s*['\"]([^'\"]+)['\"]",
                    clause.strip(),
                )
                if not match:
                    raise AssertionError(f"Unsupported removal condition clause: {clause!r}")
                removed.add(match.group(1))
    return removed


def _condition_applies_to_tfm(condition, tfm):
    if not condition:
        return True
    normalized = " ".join(condition.split())
    conjuncts = re.split(r"\s+And\s+", normalized, flags=re.IGNORECASE)
    for part in conjuncts:
        part = part.strip()
        if part == "'$(TargetFramework)' != ''":
            if not tfm:
                return False
            continue
        contains_match = re.fullmatch(
            r"\$\(TargetFramework\.Contains\(['\"]([^'\"]+)['\"]\)\)",
            part,
        )
        if contains_match:
            if contains_match.group(1) not in tfm:
                return False
            continue
        raise AssertionError(f"Unsupported target condition conjunct: {part!r}")
    return True


def _load_targets(path):
    root = ET.parse(path).getroot()
    return {
        elem.attrib["Name"]: elem
        for elem in root
        if _strip_ns(elem.tag) == "Target"
    }


def _apply_targets(targets_by_order, frameworks, tfm, configuration="Debug"):
    # Combine targets by name (last definition wins, matching MSBuild semantics).
    merged = {}
    for target_map in targets_by_order:
        for name, elem in target_map.items():
            merged[name] = elem

    remaining = set(frameworks)
    for elem in merged.values():
        cond = elem.attrib.get("Condition", "")
        if "Configuration" in cond:
            raise AssertionError(f"Unexpected Configuration filter in target condition: {cond}")
        if _condition_applies_to_tfm(cond, tfm):
            remaining -= _extract_removed_filenames(elem)
    return remaining


class RoktTargetsTest(unittest.TestCase):
    def test_rokt_targets_file_exists_and_is_valid_xml(self):
        self.assertTrue(ROKT_TARGETS.is_file(), f"Missing {ROKT_TARGETS}")
        targets = _load_targets(ROKT_TARGETS)
        self.assertEqual(len(targets), 1, f"Expected one MSBuild target, found {list(targets)}")

        name, elem = next(iter(targets.items()))
        self.assertEqual(elem.attrib.get("BeforeTargets"), "_ComputeFrameworkFilesToPublish")
        cond = elem.attrib.get("Condition", "")
        self.assertTrue(_condition_applies_to_tfm(cond, "net10.0-ios"))
        self.assertFalse(_condition_applies_to_tfm(cond, "net10.0-android"))
        self.assertFalse(_condition_applies_to_tfm(cond, ""))
        self.assertNotIn("Configuration", cond)

        payments_targets = _load_targets(PAYMENTS_TARGETS)
        self.assertNotIn(
            name,
            payments_targets,
            "Rokt target name must not collide with Payments target name",
        )

    def test_rokt_only_strips_core_xcframework_on_ios(self):
        rokt_targets = _load_targets(ROKT_TARGETS)
        frameworks = {"mParticleBinding", "mParticleRoktBinding", "HostApp"}

        for config in ("Debug", "Release"):
            remaining_ios = _apply_targets([rokt_targets], frameworks, "net10.0-ios", config)
            self.assertEqual(remaining_ios, {"mParticleRoktBinding", "HostApp"})

            remaining_android = _apply_targets([rokt_targets], frameworks, "net10.0-android", config)
            self.assertEqual(remaining_android, frameworks)

    def test_rokt_and_payments_together_strip_both_in_either_import_order(self):
        rokt_targets = _load_targets(ROKT_TARGETS)
        payments_targets = _load_targets(PAYMENTS_TARGETS)
        frameworks = {
            "mParticleBinding",
            "mParticleRoktBinding",
            "mParticleRoktPaymentsBinding",
            "HostApp",
        }

        for order in ([rokt_targets, payments_targets], [payments_targets, rokt_targets]):
            remaining = _apply_targets(order, frameworks, "net10.0-ios")
            self.assertEqual(remaining, {"mParticleRoktPaymentsBinding", "HostApp"})

    def test_rokt_csproj_packs_targets_for_direct_and_transitive_consumers(self):
        root = ET.parse(ROKT_CSPROJ).getroot()
        package_id = None
        for elem in root.iter():
            if _strip_ns(elem.tag) == "PackageId" and elem.text:
                package_id = elem.text.strip()
                break
        self.assertEqual(package_id, "mParticle.Maui.Kits.Rokt")

        expected_include = f"build/{package_id}.targets"
        package_paths = set()
        for parent in root:
            if _strip_ns(parent.tag) != "ItemGroup":
                continue
            for elem in parent:
                if _strip_ns(elem.tag) == "None" and elem.attrib.get("Include") == expected_include:
                    if parent.attrib.get("Condition"):
                        raise AssertionError(
                            f"Unexpected ItemGroup Condition around packed targets: {parent.attrib['Condition']}"
                        )
                    if elem.attrib.get("Condition"):
                        raise AssertionError(
                            f"Unexpected Condition on packed targets item: {elem.attrib['Condition']}"
                        )
                    if elem.attrib.get("Pack", "").lower() == "true":
                        for p in elem.attrib.get("PackagePath", "").split(";"):
                            p = p.strip()
                            if p:
                                package_paths.add(p)

        self.assertIn(f"build/{package_id}.targets", package_paths)
        self.assertIn(f"buildTransitive/{package_id}.targets", package_paths)

    def test_rokt_targets_not_gitignored(self):
        rel_path = ROKT_TARGETS.relative_to(REPO_ROOT)
        result = subprocess.run(
            ["git", "-C", str(REPO_ROOT), "check-ignore", "--no-index", "-q", str(rel_path)],
            check=False,
        )
        self.assertEqual(
            result.returncode,
            1,
            f"Expected {rel_path} not to be ignored (git check-ignore exit {result.returncode})",
        )

    def test_core_spm_keeps_mparticle_apple_sdk(self):
        text = CORE_PACKAGE_SWIFT.read_text(encoding="utf-8")
        uncommented = re.sub(r"//.*", "", text)
        uncommented = re.sub(r"/\*.*?\*/", "", uncommented, flags=re.DOTALL)
        self.assertIn('.product(name: "mParticle-Apple-SDK"', uncommented)


if __name__ == "__main__":
    unittest.main()
