using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using mParticle.MAUI;
using mParticle.MAUI.Rokt;

internal static class Program
{
    private static int _passed;

    public static int Main()
    {
        TestCountReplacedPages();
        TestRouteKeyPerPageInstance();
        TestResolveAndReportActiveRoute();
        TestShellVsNavigationPageRouteKeys();
        TestNamingPrecedence();
        TestNoTrackAndRouteFilter();
        TestAttributeInheritanceIsDisabled();
        TestQueryAndFragmentStripping();
        TestIsImplicitShellRoute();
        TestBuildShellRoutePath();
        TestShellRouteNormalizationAndPiiMasking();
        TestUnwrapPageNodeWithModals();
        TestResolveNavigationTopPage();
        TestResolveHost();
        TestSelectIosHostController();
        TestCoreSdkReferenceCasing();
        TestConvertEmbeddedViews();

        Console.WriteLine($"Passed {_passed} unit test assertions.");
        return 0;
    }

    private static void TestCountReplacedPages()
    {
        void Check(int expected, string? target, int openModals, params string?[] routes) => AssertEqual(
            expected, AutoScreenRouteResolver.CountReplacedPages(routes, openModals, target), $"{target} from {string.Join('/', routes)}, {openModals} modals");

        Check(1, "../step2", 0, "step1");
        Check(1, "../step2?id=1#top", 0, "step1");
        Check(2, "../../step2", 0, "step1", "sub");
        Check(1, "../step1/leaf", 0, "step1", "sub");
        // Each .. closes an open modal first.
        Check(0, "../step2", 1, "step1");
        Check(1, "../../step2", 1, "step1");
        // Shell keeps a page that the target names again.
        Check(0, "../sub/leaf", 0, "step1", "sub");
        Check(1, "../../sub/leaf", 0, "step1", "sub", "product");
        Check(0, "../../details", 0, "home", "list", "details", "edit");
        Check(1, "../../cart/items/leaf", 0, "cart/items", "product");
        Check(0, "../../cart/items", 0, "home", "list", "cart/items", "product");
        // No new page, or nothing to replace.
        Check(0, "..", 0, "step1");
        Check(0, "..?id=1", 0, "step1");
        Check(0, "step2", 0, "step1");
        Check(0, "../../step2", 0, "step1");
        Check(0, null, 0, "step1");
        AssertEqual(0, AutoScreenRouteResolver.CountReplacedPages(null, 0, "../step2"), "No pages");

        // Absolute Shell routes (// and ///).
        void CheckShell(int expected, string? target, int openModals, string?[] shellRoutes, params string?[] routes) => AssertEqual(
            expected,
            AutoScreenRouteResolver.CountReplacedPages(routes, openModals, target, shellRoutes),
            $"{target} from {string.Join('/', routes)} (shell {string.Join('/', shellRoutes)}), {openModals} modals");

        var moviesShell = new string?[] { "main", "IMPL_movies", "movies" };
        Check(1, "//main/movies/confirm", 0, "details");
        Check(2, "//main/movies/confirm", 0, "details", "seats");
        Check(1, "//step1/leaf", 0, "step1", "sub");
        Check(0, "//step1/sub", 0, "step1", "sub");
        Check(2, "///main/movies/confirm", 0, "details", "seats");
        Check(2, "//main/movies/confirm?id=1#top", 0, "details", "seats");
        Check(2, "//main//movies/confirm/", 0, "details", "seats");
        Check(2, "//main/movies/confirm", 1, "details", "seats");
        Check(0, "//", 0, "details");
        Check(0, "///", 0, "details");
        Check(0, "//?id=1", 0, "details");
        Check(0, "/movies/confirm", 0, "details");
        AssertEqual(0, AutoScreenRouteResolver.CountReplacedPages(null, 0, "//main/movies/confirm"), "No pages for //");
        AssertEqual(0, AutoScreenRouteResolver.CountReplacedPages(Array.Empty<string?>(), 0, "//main/movies/confirm"), "Empty pages for //");

        CheckShell(2, "//main/movies/confirm", 0, moviesShell, "details", "seats");
        CheckShell(1, "//main/movies/details/confirm", 0, moviesShell, "details", "seats");
        CheckShell(1, "//movies/details/confirm", 0, moviesShell, "details", "seats");
        CheckShell(1, "//main/movies/details/confirm", 0, moviesShell, "movies/details", "seats");
        CheckShell(2, "//main/movies/other/details/confirm", 0, moviesShell, "details", "seats");
        CheckShell(0, "//main/movies/details", 0, moviesShell, "details", "seats");
        CheckShell(0, "//main/movies", 0, moviesShell, "details", "seats");

        // Sibling top-tab ShellContent and cross-section target resolution.
        var shellCandidates = new IReadOnlyList<string?>?[]
        {
            new string?[] { "main", "movies", "nowplaying" },
            new string?[] { "main", "movies", "upcoming" },
            new string?[] { "main", "theaters", "nearby" },
        };

        void CheckBestShell(int expectedIndex, int expectedReplaced, string? target, params string?[] routes)
        {
            var index = AutoScreenRouteResolver.FindBestMatchingShellPrefixIndex(shellCandidates, target);
            AssertEqual(expectedIndex, index, $"Best shell candidate for {target}");
            var selected = index >= 0 ? shellCandidates[index] : shellCandidates[0];
            AssertEqual(
                expectedReplaced,
                AutoScreenRouteResolver.CountReplacedPages(routes, 0, target, selected),
                $"Replaced pages for {target} with candidate {index}");
        }

        CheckBestShell(1, 0, "//main/movies/upcoming/details/seats/confirm", "details", "seats");
        CheckBestShell(1, 1, "//main/movies/upcoming/details/confirm", "details", "seats");
        CheckBestShell(1, 2, "//main/movies/upcoming/confirm", "details", "seats");
        CheckBestShell(1, 0, "///main/movies/upcoming/details/seats/confirm?id=1#top", "details", "seats");
        CheckBestShell(1, 0, "//upcoming/details/seats/confirm", "details", "seats");
        CheckBestShell(1, 2, "//main/movies/upcoming/nowplaying/confirm", "details", "seats");
        CheckBestShell(0, 2, "//main/movies/other/details/confirm", "details", "seats");
        CheckBestShell(2, 2, "//main/theaters/confirm", "details", "seats");
        CheckBestShell(2, 1, "//main/theaters/info/confirm", "info", "map");
        CheckBestShell(-1, 2, "//unknown/confirm", "details", "seats");
        CheckBestShell(-1, 0, "//", "details", "seats");
        CheckBestShell(-1, 0, "//?id=1", "details", "seats");
        CheckBestShell(-1, 1, "../confirm", "details");
        CheckBestShell(-1, 0, null, "details");
    }

    private static void TestRouteKeyPerPageInstance()
    {
        var resolver = new AutoScreenRouteResolver();
        var first = new PlainPage();
        var second = new PlainPage();

        var firstKeyA = resolver.GetOrCreateRouteKey(first);
        var firstKeyB = resolver.GetOrCreateRouteKey(first);
        var secondKey = resolver.GetOrCreateRouteKey(second);

        AssertEqual(firstKeyA, firstKeyB, "Same page instance must keep the same routeKey");
        AssertTrue(!string.IsNullOrEmpty(firstKeyA), "routeKey must be non-empty");
        AssertTrue(firstKeyA != secondKey, "Distinct instances of the same page type must get distinct routeKeys");
        AssertTrue(!firstKeyA!.Contains(nameof(PlainPage), StringComparison.Ordinal), "routeKey must not embed page name");
        AssertEqual<string?>(null, resolver.GetOrCreateRouteKey(null), "Null page must return null routeKey");
    }

    private static void TestResolveAndReportActiveRoute()
    {
        string? lastRouteKey = null;
        var reporting = false;
        var reportCalls = 0;

        // First call before PageAppearing reports once, caches the key, and returns it.
        var firstKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-1",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return true;
            });
        AssertEqual("maui-page-1", firstKey, "First call before PageAppearing must return the reported routeKey");
        AssertEqual("maui-page-1", lastRouteKey, "First successful report must cache routeKey");
        AssertEqual(1, reportCalls, "First call must invoke report once");
        AssertTrue(!reporting, "Reporting guard must reset after report completes");

        // Repeat call with the same routeKey returns it without re-reporting.
        var repeatKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-1",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return true;
            });
        AssertEqual("maui-page-1", repeatKey, "Repeat call with the same routeKey must return it");
        AssertEqual(1, reportCalls, "Repeat call must not invoke report again");

        // Navigation to a new routeKey reports the new page and updates the cache.
        var nextKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-2",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return true;
            });
        AssertEqual("maui-page-2", nextKey, "Navigation to a new routeKey must return the new key");
        AssertEqual("maui-page-2", lastRouteKey, "Navigation to a new routeKey must update the cached key");
        AssertEqual(2, reportCalls, "Navigation to a new routeKey must invoke report");

        // Declined report returns null and clears the cache so the next call retries.
        var declinedKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-3",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return false;
            });
        AssertEqual<string?>(null, declinedKey, "Declined report must return null instead of an unregistered key");
        AssertEqual<string?>(null, lastRouteKey, "Declined report must clear lastRouteKey");
        AssertEqual(3, reportCalls, "Declined report must have invoked report");

        var retryKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-3",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return true;
            });
        AssertEqual("maui-page-3", retryKey, "Next call after a declined report must retry and return the key");
        AssertEqual("maui-page-3", lastRouteKey, "Retry success must cache the routeKey");
        AssertEqual(4, reportCalls, "Retry after declined report must invoke report");

        // Null and empty route keys clear the cache and return null without reporting.
        AssertEqual<string?>(
            null,
            AutoScreenRouteResolver.ResolveAndReportActiveRoute(null, ref lastRouteKey, ref reporting, () => { reportCalls++; return true; }),
            "Null routeKey must return null");
        AssertEqual<string?>(null, lastRouteKey, "Null routeKey must clear lastRouteKey");
        lastRouteKey = "maui-page-3";
        AssertEqual<string?>(
            null,
            AutoScreenRouteResolver.ResolveAndReportActiveRoute(string.Empty, ref lastRouteKey, ref reporting, () => { reportCalls++; return true; }),
            "Empty routeKey must return null");
        AssertEqual<string?>(null, lastRouteKey, "Empty routeKey must clear lastRouteKey");
        AssertEqual(4, reportCalls, "Null and empty route keys must not invoke report");

        // Re-entrant call during reporting skips recursing, returns null instead of the previous
        // page's cached key, and leaves lastRouteKey unchanged until the outer report finishes
        // (even if the nested lookup has a null or empty routeKey).
        lastRouteKey = "maui-page-3";
        string? reentrantKey = "sentinel";
        string? reentrantNullKey = "sentinel";
        string? lastRouteKeyDuringReentry = null;
        var outerKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-4",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                reentrantKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
                    "maui-page-4",
                    ref lastRouteKey,
                    ref reporting,
                    () =>
                    {
                        reportCalls++;
                        return true;
                    });
                reentrantNullKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
                    null,
                    ref lastRouteKey,
                    ref reporting,
                    () =>
                    {
                        reportCalls++;
                        return true;
                    });
                lastRouteKeyDuringReentry = lastRouteKey;
                return true;
            });
        AssertEqual("maui-page-4", outerKey, "Outer call must return the reported routeKey");
        AssertEqual<string?>(null, reentrantKey, "Re-entrant call must return null instead of the previous cached key");
        AssertEqual<string?>(null, reentrantNullKey, "Re-entrant call with null routeKey must return null");
        AssertEqual("maui-page-3", lastRouteKeyDuringReentry, "Re-entrant call must not clear lastRouteKey before the outer report finishes");
        AssertEqual("maui-page-4", lastRouteKey, "Outer call must cache the reported routeKey");
        AssertEqual(5, reportCalls, "Re-entrant call must not invoke report a second time");
        AssertTrue(!reporting, "Reporting guard must reset after re-entrant report");

        // Exception thrown by report propagates and resets the guard for future calls.
        Exception? caught = null;
        try
        {
            AutoScreenRouteResolver.ResolveAndReportActiveRoute(
                "maui-page-5",
                ref lastRouteKey,
                ref reporting,
                () =>
                {
                    reportCalls++;
                    throw new InvalidOperationException("report failed");
                });
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        AssertTrue(caught is InvalidOperationException, "Exception from report must propagate");
        AssertTrue(!reporting, "Reporting guard must reset when report throws");

        var afterThrowKey = AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            "maui-page-5",
            ref lastRouteKey,
            ref reporting,
            () =>
            {
                reportCalls++;
                return true;
            });
        AssertEqual("maui-page-5", afterThrowKey, "Subsequent call after report exception must not be blocked");
        AssertEqual("maui-page-5", lastRouteKey, "Subsequent call after exception must cache the reported key");
        AssertEqual(7, reportCalls, "Subsequent call after report exception must invoke report");
    }

    private static void TestShellVsNavigationPageRouteKeys()
    {
        var resolver = new AutoScreenRouteResolver();
        var shellPage = new PlainPage();
        var shellModalPage = new EditModalPage();
        var navPage = new PlainPage();

        var shellRoute = AutoScreenRouteResolver.BuildShellRoutePath(
            itemRoute: "animals",
            sectionRoute: "IMPL_cats",
            contentRoute: "cats");
        var shellModalRoute = AutoScreenRouteResolver.BuildShellRoutePath(
            itemRoute: "animals",
            sectionRoute: "IMPL_cats",
            contentRoute: "cats",
            modalRoutes: new string?[] { "editmodal" });

        // Both PageAppearing and Shell.Navigated resolve via the same live-hierarchy function.
        var appearingName = AutoScreenRouteResolver.ResolveScreenName(shellPage, shellRoute, null, null);
        var navigatedName = AutoScreenRouteResolver.ResolveScreenName(shellPage, shellRoute, null, null);
        var appearingKey = resolver.GetOrCreateRouteKey(shellPage);
        var navigatedKey = resolver.GetOrCreateRouteKey(shellPage);

        AssertEqual("/animals/cats", appearingName, "Shell page must resolve to normalized live hierarchy route");
        AssertEqual(appearingName, navigatedName, "PageAppearing and Shell.Navigated must emit the same Shell name");
        AssertEqual(appearingKey, navigatedKey, "PageAppearing and Shell.Navigated must emit the same Shell routeKey");

        var modalAppearingName = AutoScreenRouteResolver.ResolveScreenName(shellModalPage, shellModalRoute, null, null);
        var modalNavigatedName = AutoScreenRouteResolver.ResolveScreenName(shellModalPage, shellModalRoute, null, null);
        var modalKey = resolver.GetOrCreateRouteKey(shellModalPage);

        AssertEqual("/animals/cats/editmodal", modalAppearingName, "Shell modal page must include its modal route");
        AssertEqual(modalAppearingName, modalNavigatedName, "Shell modal PageAppearing and Navigated must agree");
        AssertTrue(modalKey != appearingKey, "Shell modal page must get a distinct routeKey from its host page");

        // NavigationPage pages have no Shell route, so they fall back to page type name with their own key.
        var navName = AutoScreenRouteResolver.ResolveScreenName(navPage, shellRoute: null, null, null);
        var navKey = resolver.GetOrCreateRouteKey(navPage);

        AssertEqual(nameof(PlainPage), navName, "NavigationPage page must fall back to type name when no Shell route is present");
        AssertTrue(navKey != appearingKey, "NavigationPage instance must get a distinct routeKey from Shell instance of same type");
        AssertTrue(navKey != modalKey, "NavigationPage instance must get a distinct routeKey from Shell modal instance");
    }

    private static void TestNamingPrecedence()
    {
        var attrPage = new AnnotatedPage();
        var plainPage = new PlainPage();

        AssertEqual(
            "ExtractorName",
            AutoScreenRouteResolver.ResolveScreenName(
                attrPage,
                "//tabs/home?email=example@test.com",
                _ => "ExtractorName?token=secret#frag",
                null),
            "NameExtractor must take precedence over attribute and Shell route, with query/fragment stripped");

        AssertEqual(
            "CustomScreen",
            AutoScreenRouteResolver.ResolveScreenName(
                attrPage,
                "//tabs/home",
                _ => "   ",
                null),
            "Whitespace NameExtractor result must fall back to MParticleScreenAttribute");

        AssertEqual(
            "/tabs/home",
            AutoScreenRouteResolver.ResolveScreenName(
                plainPage,
                "//tabs/home?user=123#section",
                null,
                null),
            "Shell route must take precedence over page type name");

        AssertEqual(
            nameof(PlainPage),
            AutoScreenRouteResolver.ResolveScreenName(
                plainPage,
                null,
                null,
                null),
            "Page type name must be used when no extractor, attribute, or Shell route is present");

        AssertEqual(
            nameof(PlainPage),
            AutoScreenRouteResolver.ResolveScreenName(
                plainPage,
                "///?query=only",
                null,
                null),
            "Root-only or query-only Shell route must fall back to page type name");
    }

    private static void TestNoTrackAndRouteFilter()
    {
        var noTrackPage = new NoTrackPage();
        var plainPage = new PlainPage();

        AssertEqual<string?>(
            null,
            AutoScreenRouteResolver.ResolveScreenName(
                noTrackPage,
                "//secret",
                _ => "ShouldNotTrack",
                null),
            "MParticleNoTrackAttribute must suppress tracking even when NameExtractor is set");

        AssertTrue(
            !AutoScreenRouteResolver.ShouldTrackPage(noTrackPage, null),
            "ShouldTrackPage must return false for MParticleNoTrackAttribute");

        AssertEqual<string?>(
            null,
            AutoScreenRouteResolver.ResolveScreenName(
                plainPage,
                "//home",
                null,
                p => p is not PlainPage),
            "RouteFilter returning false must suppress tracking");

        AssertEqual(
            nameof(PlainPage),
            AutoScreenRouteResolver.ResolveScreenName(
                plainPage,
                null,
                null,
                p => p is PlainPage),
            "RouteFilter returning true must allow tracking");
    }

    private static void TestAttributeInheritanceIsDisabled()
    {
        var noTrackChild = new DerivedFromNoTrackPage();
        var annotatedChild = new DerivedFromAnnotatedPage();

        AssertTrue(
            AutoScreenRouteResolver.ShouldTrackPage(noTrackChild, null),
            "MParticleNoTrackAttribute uses Inherited=false so subclasses remain tracked");
        AssertEqual(
            nameof(DerivedFromAnnotatedPage),
            AutoScreenRouteResolver.ResolveScreenName(annotatedChild, null, null, null),
            "MParticleScreenAttribute uses Inherited=false so subclasses fall back to their own type name");
    }

    private static void TestQueryAndFragmentStripping()
    {
        AssertEqual("/orders", AutoScreenRouteResolver.StripQueryAndFragment("/orders?id=42"), "Query must be stripped");
        AssertEqual("/orders", AutoScreenRouteResolver.StripQueryAndFragment("/orders#top"), "Fragment must be stripped");
        AssertEqual("/orders", AutoScreenRouteResolver.StripQueryAndFragment("  /orders#top?x=1  "), "First of query/fragment must cut");
        AssertEqual<string?>(null, AutoScreenRouteResolver.StripQueryAndFragment("?a=b"), "Query-only string must return null");
        AssertEqual<string?>(null, AutoScreenRouteResolver.StripQueryAndFragment("   "), "Whitespace must return null");
    }

    private static void TestIsImplicitShellRoute()
    {
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute(null), "Null route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute(""), "Empty route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("   "), "Whitespace route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("IMPL_TabBar1"), "IMPL_ route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("D_FAULT_ShellContent2"), "D_FAULT_ route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("/IMPL_Section"), "Leading slash before IMPL_ is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("?id=42"), "Query-only route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("/#top"), "Fragment-only route is implicit");
        AssertTrue(AutoScreenRouteResolver.IsImplicitShellRoute("/ /"), "Slash-wrapped whitespace route is implicit");
        AssertTrue(!AutoScreenRouteResolver.IsImplicitShellRoute("home"), "Explicit route is not implicit");
        AssertTrue(!AutoScreenRouteResolver.IsImplicitShellRoute("editmodal"), "Explicit modal route is not implicit");
    }

    private static void TestBuildShellRoutePath()
    {
        AssertEqual(
            "/tabs/home",
            AutoScreenRouteResolver.BuildShellRoutePath("tabs", "IMPL_home", "home"),
            "Implicit section segment must be skipped");

        AssertEqual(
            "/animals/cats/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                "D_FAULT_Section",
                "cats",
                stackRoutes: new string?[] { "details" }),
            "Stack page route must append after content route while skipping D_FAULT_");

        AssertEqual(
            "/animals/cats/details/sub",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "cats",
                stackRoutes: new string?[] { "details?id=42", "sub#top" }),
            "Multiple stack routes must append in order with query and fragment stripped");

        AssertEqual(
            "/animals/cats/editmodal",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                "IMPL_cats",
                "cats",
                modalRoutes: new string?[] { "editmodal" }),
            "Shell modal route must append after content route");

        AssertEqual(
            "/animals/cats/details/modal1/modal2",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                "IMPL_cats",
                "cats",
                stackRoutes: new string?[] { "details" },
                modalRoutes: new string?[] { "modal1", "", "modal2" }),
            "Modal stack must append explicit modal routes and skip empty entries");

        AssertEqual(
            "/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "D_FAULT_TabBar1",
                "IMPL_Section1",
                "D_FAULT_Content1",
                stackRoutes: new string?[] { "details" }),
            "Unnamed hierarchy with pushed route must return the pushed route");

        AssertEqual<string?>(
            null,
            AutoScreenRouteResolver.BuildShellRoutePath(
                "D_FAULT_TabBar1",
                "IMPL_Section1",
                "D_FAULT_Content1"),
            "All-implicit hierarchy must return null so caller falls back to page type name");

        AssertEqual(
            "/orders/:id",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "orders",
                null,
                null,
                stackRoutes: new string?[] { "8812?email=user@example.com" }),
            "BuildShellRoutePath must normalize and mask sensitive segments");

        AssertEqual(
            "/animals/monkeys/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                "IMPL_monkeys",
                "monkeys",
                stackRoutes: new string?[] { "monkeys/details" }),
            "Contextual two-segment stack route must collapse overlapping leading segment");

        AssertEqual(
            "/animals/monkeys/details/reviews",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "monkeys",
                stackRoutes: new string?[] { "animals/monkeys/details", "details/reviews" }),
            "Multi-segment contextual routes must collapse all leading overlapping segments");

        AssertEqual(
            "/animals/monkeys/details/edit",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "monkeys",
                stackRoutes: new string?[] { "monkeys/details" },
                modalRoutes: new string?[] { "details/edit" }),
            "Contextual modal route must collapse overlapping leading segment");

        AssertEqual(
            "/animals/mammals/monkeys/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "mammals/monkeys",
                stackRoutes: new string?[] { "monkeys/details" }),
            "Multi-segment content route must collapse against contextual stack route");

        AssertEqual(
            "/animals/monkeys/details/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "monkeys",
                stackRoutes: new string?[] { "details", "details" }),
            "Single-segment recursive push must keep the leaf segment");

        AssertEqual(
            "/animals/monkeys/details/details",
            AutoScreenRouteResolver.BuildShellRoutePath(
                "animals",
                null,
                "monkeys",
                stackRoutes: new string?[] { "monkeys/details", "monkeys/details" }),
            "Recursive push of a contextual route must collapse the full overlap and keep the leaf segment");

        AssertEqual(
            "/tabs/home",
            AutoScreenRouteResolver.BuildShellRoutePath("tabs", "/ /", "home"),
            "Slash-wrapped whitespace section route must be skipped");
    }

    private static void TestShellRouteNormalizationAndPiiMasking()
    {
        AssertEqual(
            "/orders/:id",
            AutoScreenRouteResolver.NormalizeShellRoute("//orders/8812?email=user@example.com"),
            "Numeric segment must be masked and query stripped");

        AssertEqual(
            "/users/:id/profile",
            AutoScreenRouteResolver.NormalizeShellRoute("//users/550e8400-e29b-41d4-a716-446655440000/profile"),
            "Hyphenated UUID segment must be masked");

        AssertEqual(
            "/items/:id",
            AutoScreenRouteResolver.NormalizeShellRoute("//items/0123456789abcdef0123456789abcdef"),
            "Compact 32-hex UUID segment must be masked");

        AssertEqual(
            "/users/:id",
            AutoScreenRouteResolver.NormalizeShellRoute("//users/person%40example.com"),
            "Encoded email segment must be masked");

        AssertEqual(
            "/contact/:id",
            AutoScreenRouteResolver.NormalizeShellRoute("//contact/00-00-00-00"),
            "Formatted phone-like digit-and-separator segment must be masked");

        AssertEqual(
            "/profile/:id",
            AutoScreenRouteResolver.NormalizeShellRoute("//profile/1990-01-15"),
            "Formatted date segment must be masked");

        AssertEqual(
            "/catalog/shoes/v2",
            AutoScreenRouteResolver.NormalizeShellRoute("///catalog/shoes/v2/"),
            "Non-sensitive path segments must be preserved with normalized slashes");
    }

    private static void TestUnwrapPageNodeWithModals()
    {
        // Regression: after a modal push completes, MAUI points the modal's Navigation at the
        // window's Navigation, so modal.Navigation.ModalStack has the modal itself on top.
        var shell = new TestPageNode { IsContainer = true };
        var modal = new TestPageNode();
        shell.Child = new TestPageNode();
        shell.ModalTop = modal;
        modal.ModalTop = modal;

        AssertTrue(
            ReferenceEquals(modal, UnwrapTestNode(shell)),
            "Modal whose ModalStack points to itself must unwrap to the modal instead of null");

        // Modal NavigationPage wrapping a leaf page where both share the window ModalStack.
        var modalNavChild = new TestPageNode();
        var modalNav = new TestPageNode { IsContainer = true, Child = modalNavChild };
        shell.ModalTop = modalNav;
        modalNav.ModalTop = modalNav;
        modalNavChild.ModalTop = modalNav;

        AssertTrue(
            ReferenceEquals(modalNavChild, UnwrapTestNode(shell)),
            "Modal NavigationPage sharing the window ModalStack must unwrap to its child page");

        // Stacked modals resolve through intermediate modals to the top modal without looping.
        var outerModal = new TestPageNode();
        var innerModal = new TestPageNode();
        shell.ModalTop = outerModal;
        outerModal.ModalTop = innerModal;
        innerModal.ModalTop = innerModal;

        AssertTrue(
            ReferenceEquals(innerModal, UnwrapTestNode(shell)),
            "Stacked modals must resolve to the top modal");

        // An empty modal container must still return null rather than the container itself.
        var emptyModalNav = new TestPageNode { IsContainer = true, Child = null };
        shell.ModalTop = emptyModalNav;
        emptyModalNav.ModalTop = emptyModalNav;

        AssertEqual<TestPageNode?>(
            null,
            UnwrapTestNode(shell),
            "Empty modal container must return null");

        // Non-modal container chain unwraps through all containers.
        var leaf = new TestPageNode();
        var navContainer = new TestPageNode { IsContainer = true, Child = leaf };
        var rootShell = new TestPageNode { IsContainer = true, Child = navContainer };

        AssertTrue(
            ReferenceEquals(leaf, UnwrapTestNode(rootShell)),
            "Non-modal container chain must unwrap to the leaf page");

        // Container cycle terminates safely with null.
        var cycleA = new TestPageNode { IsContainer = true };
        var cycleB = new TestPageNode { IsContainer = true, Child = cycleA };
        cycleA.Child = cycleB;

        AssertEqual<TestPageNode?>(
            null,
            UnwrapTestNode(cycleA),
            "Container cycle must return null");
    }

    private static void TestResolveNavigationTopPage()
    {
        var root = new TestPageNode();
        var middle = new TestPageNode();
        var inserted = new TestPageNode();
        var closing = new TestPageNode();

        // Back pop during OnAppearing: CurrentPage is still the closing page while NavigationStack ends with root.
        AssertTrue(
            ReferenceEquals(
                root,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { root }, closing, root, null)),
            "Back pop during OnAppearing must return the new stack top instead of stale CurrentPage");

        // InsertPageBefore + PopAsync during OnAppearing: CurrentPage is still the closing page.
        AssertTrue(
            ReferenceEquals(
                inserted,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { root, inserted }, closing, root, null)),
            "InsertPageBefore + PopAsync during OnAppearing must return the inserted page instead of stale CurrentPage");

        // PopToRootAsync during OnAppearing: both CurrentPage and NavigationStack still hold the closing page.
        AssertTrue(
            ReferenceEquals(
                root,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { root, middle, closing }, closing, root, closing)),
            "PopToRootAsync during OnAppearing must return RootPage while stack still ends with the closing page");

        // PopToRootAsync with null RootPage must not return the closing page.
        AssertEqual<TestPageNode?>(
            null,
            AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { closing }, closing, null, closing),
            "PopToRootAsync with null RootPage must return null rather than the closing page");

        // PopToRoot marker for a different page must not override the stack top.
        AssertTrue(
            ReferenceEquals(
                middle,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { root, middle }, closing, root, closing)),
            "PopToRoot marker for another page must not redirect to RootPage");

        // Empty or null stack falls back to CurrentPage, and still honors PopToRoot.
        AssertTrue(
            ReferenceEquals(
                closing,
                AutoScreenRouteResolver.ResolveNavigationTopPage(Array.Empty<TestPageNode>(), closing, root, null)),
            "Empty NavigationStack must fall back to CurrentPage");
        AssertTrue(
            ReferenceEquals(
                root,
                AutoScreenRouteResolver.ResolveNavigationTopPage(null, closing, root, closing)),
            "Null NavigationStack must fall back to CurrentPage and apply PopToRoot");

        // Reference identity: a value-equal instance must not match the stack top.
        var eqA = new ValueEqualItem("page");
        var eqB = new ValueEqualItem("page");
        AssertTrue(
            ReferenceEquals(
                eqA,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new[] { eqA }, eqA, new ValueEqualItem("root"), eqB)),
            "PopToRoot comparison must use reference identity rather than value equality");

        // Last stack entry null falls back to CurrentPage.
        AssertTrue(
            ReferenceEquals(
                closing,
                AutoScreenRouteResolver.ResolveNavigationTopPage(new TestPageNode?[] { root, null }, closing, root, null)),
            "Null last entry in NavigationStack must fall back to CurrentPage");

        // UnwrapPageNode through TabbedPage -> NavigationPage during OnAppearing with stale CurrentPage.
        var navStack = new[] { root, inserted };
        var navNode = new TestPageNode { IsContainer = true, Child = closing };
        var tabbedNode = new TestPageNode { IsContainer = true, Child = navNode };
        TestPageNode? UnwrapWithTop(TestPageNode? poppingToRoot) =>
            AutoScreenRouteResolver.UnwrapPageNode(
                tabbedNode,
                static n => n.ModalTop,
                static n => n.IsContainer,
                n => ReferenceEquals(n, navNode)
                    ? AutoScreenRouteResolver.ResolveNavigationTopPage(navStack, n.Child, root, poppingToRoot)
                    : n.Child);

        AssertTrue(
            ReferenceEquals(inserted, UnwrapWithTop(null)),
            "Unwrapping TabbedPage -> NavigationPage during OnAppearing must resolve the inserted page");

        navStack = new[] { root, middle, closing };
        AssertTrue(
            ReferenceEquals(root, UnwrapWithTop(closing)),
            "Unwrapping TabbedPage -> NavigationPage during PopToRootAsync must resolve RootPage");
    }

    private static void TestResolveHost()
    {
        var fallbackCalls = 0;

        var fromInvalidOp = AutoScreenRouteResolver.ResolveHost<TestHost>(
            host: null,
            () =>
            {
                fallbackCalls++;
                throw new InvalidOperationException("sensitive-window-detail");
            },
            out var invalidOpError,
            out var invalidOpHost);
        AssertEqual<TestHost?>(null, fromInvalidOp, "Throwing provider must return null host");
        AssertTrue(!invalidOpHost, "Throwing provider must not mark host type invalid");
        AssertEqual(nameof(InvalidOperationException), invalidOpError, "Error must record only exception type name");
        AssertEqual(1, fallbackCalls, "Provider must be called when host is null");

        var fromNullRef = AutoScreenRouteResolver.ResolveHost<TestHost>(
            host: null,
            () => throw new NullReferenceException("no root view controller"),
            out var nullRefError,
            out var nullRefInvalidHost);
        AssertEqual<TestHost?>(null, fromNullRef, "NullReferenceException from provider must return null host");
        AssertTrue(!nullRefInvalidHost, "NullReferenceException must not mark host type invalid");
        AssertEqual(nameof(NullReferenceException), nullRefError, "NullReferenceException type name must be recorded");

        var fromNull = AutoScreenRouteResolver.ResolveHost<TestHost>(
            host: null,
            () => null,
            out var nullError,
            out var nullInvalidHost);
        AssertEqual<TestHost?>(null, fromNull, "Null provider result must return null host");
        AssertTrue(!nullInvalidHost, "Null provider result must not mark host type invalid");
        AssertEqual<string?>(null, nullError, "Null provider result must not report an exception");

        var resolvedHost = new TestHost();
        var fromProvider = AutoScreenRouteResolver.ResolveHost<TestHost>(
            host: null,
            () => resolvedHost,
            out var providerError,
            out var providerInvalidHost);
        AssertTrue(ReferenceEquals(resolvedHost, fromProvider), "Valid provider result must be returned");
        AssertTrue(!providerInvalidHost, "Valid provider result must not mark host type invalid");
        AssertEqual<string?>(null, providerError, "Valid provider result must not report an exception");

        var explicitHost = new TestHost();
        var providerInvoked = false;
        var fromExplicit = AutoScreenRouteResolver.ResolveHost<TestHost>(
            explicitHost,
            () =>
            {
                providerInvoked = true;
                return resolvedHost;
            },
            out var explicitError,
            out var explicitInvalidHost);
        AssertTrue(ReferenceEquals(explicitHost, fromExplicit), "Explicit valid host must be returned");
        AssertTrue(!providerInvoked, "Provider must not be called when explicit valid host is supplied");
        AssertTrue(!explicitInvalidHost, "Explicit valid host must not be marked invalid");
        AssertEqual<string?>(null, explicitError, "Explicit valid host must not report an exception");

        var wrongHost = AutoScreenRouteResolver.ResolveHost<TestHost>(
            new object(),
            () =>
            {
                providerInvoked = true;
                return resolvedHost;
            },
            out var wrongError,
            out var wrongInvalidHost);
        AssertEqual<TestHost?>(null, wrongHost, "Unexpected host type must return null");
        AssertTrue(wrongInvalidHost, "Unexpected host type must set invalidHost");
        AssertEqual<string?>(null, wrongError, "Unexpected host type must not report an exception");
        AssertTrue(!providerInvoked, "Provider must not be called when explicit host has wrong type");
    }

    private static void TestSelectIosHostController()
    {
        var rootHost = new TestHost();
        var otherSceneRootHost = new TestHost();
        var sameSceneRootHost = new TestHost();
        var closingModalHost = new TestHost();
        var detachedModalHost = new TestHost();

        var sceneA = new object();
        var sceneB = new object();

        var reportingWindow = new TestWindow { Scene = sceneA, IsNormalVisible = true, Root = rootHost };
        var hiddenSceneAWindow = new TestWindow { Scene = sceneA, IsNormalVisible = false, Root = rootHost };
        var sameSceneWindow = new TestWindow { Scene = sceneA, IsNormalVisible = true, Root = sameSceneRootHost };
        var otherSceneWindow = new TestWindow { Scene = sceneB, IsNormalVisible = true, Root = otherSceneRootHost };

        // Failing case (T5): closing a Shell modal reports the page below while current is still the modal.
        var nonModalDuringClose = WrapperHostSelector.SelectIosHostController(
            preferRootController: true,
            () => closingModalHost,
            vc => WrapperHostSelector.PickWindowRoot(
                reportingWindow,
                vc?.Window,
                static w => w.IsNormalVisible,
                static w => w.Root,
                static (a, b) => ReferenceEquals(a.Scene, b.Scene)),
            vc => ReferenceEquals(vc, closingModalHost));
        AssertTrue(ReferenceEquals(rootHost, nonModalDuringClose), "Non-modal page must use reporting window root controller instead of closing modal");

        // Non-null detached closing modal (no window) uses reporting window root and never returns modal.
        var nonModalDetached = WrapperHostSelector.SelectIosHostController(
            preferRootController: true,
            () => detachedModalHost,
            vc => WrapperHostSelector.PickWindowRoot(
                reportingWindow,
                vc?.Window,
                static w => w.IsNormalVisible,
                static w => w.Root,
                static (a, b) => ReferenceEquals(a.Scene, b.Scene)),
            vc => ReferenceEquals(vc, detachedModalHost));
        AssertTrue(ReferenceEquals(rootHost, nonModalDetached), "Non-null detached closing modal must resolve root from reporting window");

        // Hidden reporting window may fall back to a normal visible window in the SAME scene.
        var sameSceneFallback = WrapperHostSelector.PickWindowRoot(
            hiddenSceneAWindow,
            sameSceneWindow,
            static w => w.IsNormalVisible,
            static w => w.Root,
            static (a, b) => ReferenceEquals(a.Scene, b.Scene));
        AssertTrue(ReferenceEquals(sameSceneRootHost, sameSceneFallback), "Hidden reporting window must fall back within the same scene");

        // Hidden reporting window must NOT fall back to a window in a DIFFERENT scene.
        var crossSceneBlocked = WrapperHostSelector.PickWindowRoot(
            hiddenSceneAWindow,
            otherSceneWindow,
            static w => w.IsNormalVisible,
            static w => w.Root,
            static (a, b) => ReferenceEquals(a.Scene, b.Scene));
        AssertEqual<TestHost?>(null, crossSceneBlocked, "Hidden reporting window must never fall back to a different scene");

        // Startup exception in current lookup still succeeds when reporting window already has a root.
        var startupWithRoot = WrapperHostSelector.SelectIosHostController<TestHost>(
            preferRootController: true,
            () => throw new InvalidOperationException("no current controller"),
            vc => WrapperHostSelector.PickWindowRoot(
                reportingWindow,
                vc?.Window,
                static w => w.IsNormalVisible,
                static w => w.Root,
                static (a, b) => ReferenceEquals(a.Scene, b.Scene)),
            _ => false);
        AssertTrue(ReferenceEquals(rootHost, startupWithRoot), "Startup exception must still use reporting window root when available");

        // Startup exception propagates when no window root exists.
        Exception? propagated = null;
        try
        {
            WrapperHostSelector.SelectIosHostController<TestHost>(
                preferRootController: true,
                () => throw new InvalidOperationException("no window"),
                _ => null,
                _ => false);
        }
        catch (Exception ex)
        {
            propagated = ex;
        }
        AssertTrue(propagated is InvalidOperationException, "Startup exception must propagate when no root controller exists");

        // Non-modal page must not fall back to a presented/dismissing modal when root is unavailable.
        var nonModalNoRootModal = WrapperHostSelector.SelectIosHostController<TestHost>(
            preferRootController: true,
            () => closingModalHost,
            _ => null,
            vc => ReferenceEquals(vc, closingModalHost));
        AssertEqual<TestHost?>(null, nonModalNoRootModal, "Non-modal page must return null rather than a presented modal when root is unavailable");

        // Non-modal page may keep a non-modal current controller when root window is not yet attached.
        var nonModalNoRootPlain = WrapperHostSelector.SelectIosHostController<TestHost>(
            preferRootController: true,
            () => rootHost,
            _ => null,
            _ => false);
        AssertTrue(ReferenceEquals(rootHost, nonModalNoRootPlain), "Non-modal page may keep a non-modal current controller when root window is absent");

        // Modal page keeps the current controller so native tracking does not treat it as covered.
        var rootLookupCalled = false;
        var modalPage = WrapperHostSelector.SelectIosHostController(
            preferRootController: false,
            () => closingModalHost,
            _ =>
            {
                rootLookupCalled = true;
                return rootHost;
            },
            vc => ReferenceEquals(vc, closingModalHost));
        AssertTrue(ReferenceEquals(closingModalHost, modalPage), "Modal page must keep current controller");
        AssertTrue(!rootLookupCalled, "Modal page must not look up window root controller");
    }

    private static void TestCoreSdkReferenceCasing()
    {
        const string coreRelativePath = "Sdk/MParticle.Maui.Sdk/MParticle.Maui.Sdk.csproj";
        const string expectedKitReference = "../../../../" + coreRelativePath;

        var repoRoot = FindRepositoryRoot(coreRelativePath);
        AssertTrue(repoRoot != null, $"Could not locate repository root containing {coreRelativePath}");

        var coreProjectPath = Path.Combine(repoRoot!, coreRelativePath.Replace('/', Path.DirectorySeparatorChar));
        AssertTrue(HasExactPathCasing(repoRoot!, coreRelativePath), $"Core SDK path must match exact casing on disk: {coreRelativePath}");

        var coreDoc = XDocument.Load(coreProjectPath);
        var explicitAssemblyName = coreDoc.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "AssemblyName")?.Value.Trim();
        var expectedCoreAssemblyName = string.IsNullOrEmpty(explicitAssemblyName)
            ? Path.GetFileNameWithoutExtension(coreProjectPath)
            : explicitAssemblyName;

        var kitProjectPath = Path.Combine(repoRoot!, "Kits", "rokt", "Sdk", "MParticle.Maui.Rokt", "mParticle.Maui.Kits.Rokt.csproj");
        var kitDoc = XDocument.Load(kitProjectPath);
        var coreRefs = kitDoc.Descendants()
            .Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => e.Attribute("Include")?.Value?.Replace('\\', '/') ?? string.Empty)
            .Where(include =>
                string.Equals(include, expectedKitReference, StringComparison.OrdinalIgnoreCase) ||
                include.EndsWith("/" + coreRelativePath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        AssertTrue(coreRefs.Count > 0, "Rokt kit project must reference the core SDK project");
        foreach (var include in coreRefs)
        {
            AssertEqual(expectedKitReference, include, "Rokt kit ProjectReference must match core SDK directory and file casing");
        }

        var xamlFiles = new[]
        {
            "Kits/rokt/SampleApp/MainPage.xaml",
            "Kits/rokt/VerifyApp/MainPage.xaml",
        };
        var assemblyAttrRegex = new Regex(@"assembly=([^\s""'<>]+)", RegexOptions.CultureInvariant);

        foreach (var xamlRelativePath in xamlFiles)
        {
            var xamlPath = Path.Combine(repoRoot!, xamlRelativePath.Replace('/', Path.DirectorySeparatorChar));
            var content = File.ReadAllText(xamlPath);
            var matches = assemblyAttrRegex.Matches(content)
                .Select(m => m.Groups[1].Value)
                .Where(name => string.Equals(name, expectedCoreAssemblyName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            AssertTrue(matches.Count > 0, $"{xamlRelativePath} must reference core SDK assembly {expectedCoreAssemblyName}");
            foreach (var assemblyName in matches)
            {
                AssertEqual(expectedCoreAssemblyName, assemblyName, $"{xamlRelativePath} must match core SDK assembly casing");
            }
        }
    }

    private static string? FindRepositoryRoot(string markerRelativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        var marker = markerRelativePath.Replace('/', Path.DirectorySeparatorChar);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, marker)))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private static bool HasExactPathCasing(string root, string relativePath)
    {
        var current = root;
        foreach (var segment in relativePath.Split('/'))
        {
            var match = Directory.EnumerateFileSystemEntries(current, segment)
                .Select(Path.GetFileName)
                .FirstOrDefault(name => string.Equals(name, segment, StringComparison.Ordinal));
            if (match == null)
            {
                return false;
            }

            current = Path.Combine(current, match);
        }

        return true;
    }

    private static TestPageNode? UnwrapTestNode(TestPageNode? root)
    {
        return AutoScreenRouteResolver.UnwrapPageNode(
            root,
            static n => n.ModalTop,
            static n => n.IsContainer,
            static n => n.Child);
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"FAIL: {message}");
        }

        _passed++;
    }

    private static void AssertEqual<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"FAIL: {message} (expected={expected}, actual={actual})");
        }

        _passed++;
    }

    private class PlainPage
    {
    }

    private sealed class EditModalPage
    {
    }

    [MParticleScreen("CustomScreen")]
    private class AnnotatedPage
    {
    }

    private sealed class DerivedFromAnnotatedPage : AnnotatedPage
    {
    }

    [MParticleNoTrack]
    private class NoTrackPage
    {
    }

    private sealed class DerivedFromNoTrackPage : NoTrackPage
    {
    }

    private sealed class TestHost
    {
        public TestWindow? Window { get; set; }
    }

    private sealed class TestWindow
    {
        public object? Scene { get; set; }
        public bool IsNormalVisible { get; set; }
        public TestHost? Root { get; set; }
    }

    private sealed class TestPageNode
    {
        public bool IsContainer { get; set; }
        public TestPageNode? Child { get; set; }
        public TestPageNode? ModalTop { get; set; }
    }

    private sealed class ValueEqualItem : IEquatable<ValueEqualItem>
    {
        private readonly string _key;

        public ValueEqualItem(string key) => _key = key;

        public bool Equals(ValueEqualItem? other) => other != null && string.Equals(_key, other._key, StringComparison.Ordinal);

        public override bool Equals(object? obj) => Equals(obj as ValueEqualItem);

        public override int GetHashCode() => _key.GetHashCode(StringComparison.Ordinal);
    }

    private static void TestConvertEmbeddedViews()
    {
        static Dictionary<string, FakeNativeEmbeddedView>? Convert(
            Dictionary<string, TestEmbeddedView>? views,
            List<string>? warnings,
            bool allowDuplicateKeys = false)
        {
            return EmbeddedViewConverter.Convert<TestEmbeddedView, FakeNativeEmbeddedView>(
                views,
                static view => view.Handler,
                static view => view.Handler?.PlatformView,
                warnings == null ? (Action<string>?)null : warnings.Add,
                allowDuplicateKeys);
        }

        var warnings = new List<string>();
        AssertTrue(Convert(null, warnings) == null, "Null embeddedViews map should return null");
        AssertEqual(0, warnings.Count, "Null embeddedViews map should not warn");

        AssertTrue(Convert(new Dictionary<string, TestEmbeddedView>(), warnings) == null, "Empty embeddedViews map should return null");
        AssertEqual(0, warnings.Count, "Empty embeddedViews map should not warn");

        var nativeView = new FakeNativeEmbeddedView();
        var mixedViews = new Dictionary<string, TestEmbeddedView>
        {
            ["nullView"] = null!,
            ["noHandler"] = new TestEmbeddedView(),
            ["nullPlatformView"] = new TestEmbeddedView { Handler = new TestEmbeddedViewHandler() },
            ["wrongType"] = new TestEmbeddedView { Handler = new TestEmbeddedViewHandler { PlatformView = new object() } },
            ["ready"] = new TestEmbeddedView { Handler = new TestEmbeddedViewHandler { PlatformView = nativeView } },
        };

        var converted = Convert(mixedViews, warnings);
        AssertTrue(converted != null, "Mixed embeddedViews map with a ready view should return non-null");
        AssertEqual(1, converted!.Count, "Only the ready embedded view should be kept");
        AssertTrue(converted.TryGetValue("ready", out var kept) && ReferenceEquals(nativeView, kept), "Ready native view should be preserved");
        AssertEqual(4, warnings.Count, "Each skipped embedded view should emit one warning");
        AssertTrue(warnings[0].Contains("index 0", StringComparison.Ordinal) && warnings[0].Contains("view instance is null", StringComparison.Ordinal), "Null view warning should report index 0 and null view reason");
        AssertTrue(warnings[1].Contains("index 1", StringComparison.Ordinal) && warnings[1].Contains("handler is not ready", StringComparison.Ordinal), "Null handler warning should report index 1 and handler reason");
        AssertTrue(warnings[2].Contains("index 2", StringComparison.Ordinal) && warnings[2].Contains("native view is not ready", StringComparison.Ordinal), "Null platform view warning should report index 2 and native view reason");
        AssertTrue(warnings[3].Contains("index 3", StringComparison.Ordinal) && warnings[3].Contains("platform view", StringComparison.Ordinal) && warnings[3].Contains(nameof(Object), StringComparison.Ordinal), "Unexpected platform view warning should report index 3 and platform view type");
        AssertTrue(warnings.All(w => !w.Contains("nullView", StringComparison.Ordinal) && !w.Contains("noHandler", StringComparison.Ordinal) && !w.Contains("nullPlatformView", StringComparison.Ordinal) && !w.Contains("wrongType", StringComparison.Ordinal)), "Warnings must not echo caller-supplied slot keys");

        var onlyUnready = new Dictionary<string, TestEmbeddedView>
        {
            ["firstOnAppearing"] = new TestEmbeddedView(),
        };
        AssertTrue(Convert(onlyUnready, null) == null, "Unready views with no warning callback should return null without throwing");

        var withThrowingWarn = EmbeddedViewConverter.Convert<TestEmbeddedView, FakeNativeEmbeddedView>(
            mixedViews,
            static view => view.Handler,
            static view => view.Handler?.PlatformView,
            static _ => throw new IOException("console unavailable"),
            allowDuplicateKeys: false);
        AssertTrue(withThrowingWarn != null && withThrowingWarn.Count == 1 && ReferenceEquals(nativeView, withThrowingWarn["ready"]), "Warning callback failure must not abort conversion or drop ready views");

        var keyA = string.Concat("du", "plicate");
        var keyB = string.Concat("dup", "licate");
        var firstNativeView = new FakeNativeEmbeddedView();
        var lastNativeView = new FakeNativeEmbeddedView();
        var duplicateKeyViews = new Dictionary<string, TestEmbeddedView>(StringReferenceEqualityComparer.Instance)
        {
            [keyA] = new TestEmbeddedView { Handler = new TestEmbeddedViewHandler { PlatformView = firstNativeView } },
            [keyB] = new TestEmbeddedView { Handler = new TestEmbeddedViewHandler { PlatformView = lastNativeView } },
        };
        var duplicateRejected = false;
        try
        {
            Convert(duplicateKeyViews, null, allowDuplicateKeys: false);
        }
        catch (ArgumentException)
        {
            duplicateRejected = true;
        }
        AssertTrue(duplicateRejected, "Duplicate key text admitted by a custom comparer should throw ArgumentException when allowDuplicateKeys is false");

        var duplicateLastWins = Convert(duplicateKeyViews, null, allowDuplicateKeys: true);
        AssertTrue(duplicateLastWins != null && duplicateLastWins.Count == 1 && ReferenceEquals(lastNativeView, duplicateLastWins[keyB]), "Duplicate key text should keep the last view when allowDuplicateKeys is true");
    }

    private sealed class StringReferenceEqualityComparer : IEqualityComparer<string>
    {
        public static readonly StringReferenceEqualityComparer Instance = new StringReferenceEqualityComparer();

        public bool Equals(string? x, string? y) => ReferenceEquals(x, y);

        public int GetHashCode(string obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }

    private sealed class TestEmbeddedView
    {
        public TestEmbeddedViewHandler? Handler { get; set; }
    }

    private sealed class TestEmbeddedViewHandler
    {
        public object? PlatformView { get; set; }
    }

    private sealed class FakeNativeEmbeddedView
    {
    }
}
