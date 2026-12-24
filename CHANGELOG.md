<!-- markdownlint-disable MD024 -->

# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Added automatic screen tracking for .NET MAUI apps (`AutoScreenTrackingOptions`, `MParticleScreenAttribute`, and `MParticleNoTrackAttribute`), enabled automatically on `Initialize` with opt-out via `MParticleOptions.AutoScreenTracking.Enabled = false`.
- Hooks `Application.Current.PageAppearing` and `Shell.Current.Navigated`, builds Shell routes from the live Shell hierarchy (`ShellItem`, `ShellSection`, `ShellContent`, navigation stack, and modal stack, skipping `IMPL_`/`D_FAULT_`) using the same path helper in both events so native dedupes them, assigns unique per-page-instance `routeKey` values, skips `FlyoutPage` menu pages, strips query/fragment strings, and masks numeric, UUID, email-like, phone-like, and date-like Shell path segments.
- Wired keyed Rokt placement requests (`selectPlacementsForWrapperRoute` on Android and `mp_selectPlacements:attributes:embeddedViews:config:onEvent:routeKey:` on iOS) so placements invoked from `Page.OnAppearing` resolve to the matching auto-tracked screen view ID.

### Changed

- Android now bundles mParticle Android SDK `6.3.0` (up from `6.2.0`), and iOS now builds against mParticle Apple SDK `9.11.0` and the Rokt integration `9.11.0` (up from `9.9.0`). Added internal native bindings for the `reportWrapperRoute` wrapper screen tracking SPI on both platforms. On Android, the previously public `MParticle.InvokeInternal()` binding accessor is renamed to `GetInternal` and made internal; the `6.3.0` binding also surfaces public `MParticle.IAutoScreenEnabledListener` and deprecated `MParticle.Internal` methods. The Android binding transforms also mark `MParticle.Internal.isAutoScreenTrackingActive`, `addAutoScreenEnabledListener`, and `removeAutoScreenEnabledListener` as internal.

## [5.1.0] - 2026-12-16

### Changed

- Android now bundles mParticle Android SDK `6.2.0` and Rokt Android SDK `6.6.0` (RoktUX `2.1.1`, Retrofit `3.0.0`, kotlinx-coroutines `1.11.0`), up from `6.0.0` and `6.0.1`. MAUI apps on Android now report their SDK versions: the native Rokt kit 6.2.0 passes the `maui` wrapper type and version this SDK already sets in mParticle on to the Rokt SDK, and the Rokt SDK sends the UX helper, framework and mParticle versions on its calls. The public MAUI C# API is unchanged.
- iOS now builds against mParticle Apple SDK `9.9.0` and the Rokt integration `9.9.0` (Rokt iOS SDK `5.7.0`, RoktUXHelper `2.3.0`), up from `9.7.3` and `9.7.6`, and the Rokt payment extension `5.7.0`, up from `2.0.3`. MAUI apps on iOS now report their SDK versions: the Rokt kit passes the `maui` wrapper type and version this SDK already sets in mParticle on to the Rokt SDK, and the Rokt SDK sends the UX helper, framework and mParticle versions on its calls. The public MAUI C# API is unchanged.

### Fixed

- Report this SDK's version to mParticle as three parts, such as 5.0.0, instead of four

## [5.0.0] - 2026-07-29

### Changed

- Upgraded the native Android bindings to mParticle Android SDK `6.0.0` (Kotlin `2.1.20`, Rokt SDK `6.0.1` / RoktUX `1.0.0`, coil3). The public MAUI C# API is unchanged.
- Upgraded the native iOS bindings to mParticle Apple SDK `9.3.1`, Rokt integration `9.3.1`, and the Rokt Stripe payment extension `2.0.3`.
- Android Rokt integration is now bound through the `android-rokt-kit` package (`com.mparticle.kits`) instead of `android-core`. In mParticle Android SDK 6 the Rokt API was extracted from the core SDK into the optional Rokt kit; the managed Rokt kit now bridges to it via a thin `com.mparticle.mparticleroktbinding` helper. The core binding no longer surfaces any Rokt types. `RoktConfig` (color mode and cache configuration) continues to be forwarded to the native Android Rokt kit through the helper (built from the now-relocated `com.rokt.roktsdk.RoktConfig`), preserving the behavior from SDK 5.x.
- `MParticleOptions.IdDisabled` now maps to the native Android `androidIdEnabled(bool)` builder (inverted internally); Android SDK 6 removed `androidIdDisabled(bool)`. The public option is unchanged.

### Fixed

- `MParticleOptions.LogLevel` is now forwarded to the native SDKs on both platforms. Previously it was ignored (Android never called `MParticleOptions.Builder.logLevel`, and iOS never assigned `MParticleOptions.logLevel`), so the native SDKs stayed at their default log level and `VERBOSE` diagnostics (including batch upload logs) were never emitted.

### Removed

- The request-scoped `UserAliasHandler` callback is now a no-op on Android. mParticle Android SDK 6 removed `IdentityApiRequest.Builder.userAliasHandler`; aliasing is done explicitly via the identity API. The public `UserAliasHandler` surface is retained for source compatibility.

## [4.2.0] - 2026-05-15

This release upgrades the iOS binding to mParticle Apple SDK 9 and contains breaking changes. See [MIGRATING.md](./MIGRATING.md) for the full 4.x → 5.0 upgrade guide.

### Added

- iOS-only `RoktApi.SelectShoppableAds` C# API, wrapping the `selectShoppableAds:attributes:config:onEvent:` selector from mParticle Apple SDK 9. Android exposes a no-op bridge for API compatibility until native support lands, matching the Flutter and React Native SDKs. Requires a payment extension to be registered on the native iOS side.
- `Show Rokt Shoppable Ads (iOS)` demo button in the Rokt sample app.
- iOS CNAME routing support via `MParticleOptions.NetworkOptions.CustomBaseUrl`, mapped to Apple SDK `MPNetworkOptions.customBaseURL`.
- Android CNAME routing support via `MParticleOptions.NetworkOptions.CustomBaseUrl`, mapped to Android `com.mparticle.networking.NetworkOptions`.

### Changed

- **BREAKING**: iOS minimum deployment target raised from `11.0` to `15.0`.
- **BREAKING**: Updated iOS SPM dependency from `mparticle-apple-sdk` 8.40.0 to 9.0.0 in both the core SDK and Rokt kit.
- **BREAKING**: Rokt kit now depends on the renamed `mp-apple-integration-rokt` 9.0.0 package (was `mparticle-apple-integration-rokt` 8.3.2).
- Update iOS SPM dependency versions to Apple SDK `9.2.0` and Rokt integration `9.2.0`.
- **BREAKING**: `MParticleOptions.LocationTracking` is now Android-only; it is silently ignored on iOS because Apple SDK 9 removed `beginLocationTracking:` / `endLocationTracking`.
- **BREAKING** (iOS binding surface): Renamed `iOSBinding.MPRoktEmbeddedView` to `iOSBinding.RoktEmbeddedView`; the factory `CreateMPRoktEmbeddedView()` was removed in favor of direct construction.
- **BREAKING** (iOS binding surface): Removed `iOSBinding.MPProduct.UnitPrice`; use `iOSBinding.MPProduct.Price` (`NSNumber`) instead. The cross-platform `MParticle.Maui.Sdk.Product.UnitPrice` is unchanged.
- **BREAKING**: Renamed MAUI payments helper from `RoktStripePaymentExtension` to `RoktPaymentExtension`.
- iOS binding is now built as a static SPM product; `mParticle_Apple_SDK.xcframework` and `Rokt_Widget.xcframework` are no longer copied as separate resources.
- Updated Android dependencies to `android-core`/`android-rokt-kit`/`android-kit-base` `5.79.0` and aligned Rokt transitive AAR versions (`4.14.3` / `0.9.3`).

### Fixed

- iOS `RoktPlacementClosed` now forwards the placement identifier to the `RoktEventCallback.OnUnLoad` handler instead of a hardcoded `"Unknown"`, matching the pattern used for `RoktEmbeddedSizeChanged` and the behavior of the sibling Flutter and React Native SDKs.

## [4.1.1] - 2026-03-20

### Fixed

- Missing mParticleRoktBindingiOS.xcframework in the NuGet package
- Issue with ProxyAppDelegate by disabling ProxyAppDelegate in iOS binding (NSProxy incompatible with MAUI)

## [4.1.0] - 2026-02-16

### Changed

- Upgraded target frameworks from .NET 8.0 to .NET 10.0 MAUI for all SDK and sample projects
- Updated Android dependencies

### Fixed

- Resolved XA4212 build error with AndroidX.Navigation.Compose on .NET 10 MAUI

## [4.0.1] - 2025-11-18

### Fixed

- Corrected filename for Rokt kit CSPROJ file from `MParticle.Maui.Kits.Rokt` to `mParticle.Maui.Kits.Rokt`

## [4.0.0] - 2025-11-11

### Changed

- Restructured project to not hardcode XCFrameworks and AAR files

## [3.0.0] - 2025-01-31

### Changed

- First release of the new MAUI only package: mParticle.MAUI

[unreleased]: https://github.com/mParticle/mparticle-maui-sdk/compare/5.1.0...HEAD
[5.1.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/5.0.0...5.1.0
[5.0.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/4.2.0...5.0.0
[4.2.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/4.1.1...4.2.0
[4.1.1]: https://github.com/mParticle/mparticle-maui-sdk/compare/4.1.0...4.1.1
[4.1.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/4.0.1...4.1.0
[4.0.1]: https://github.com/mParticle/mparticle-maui-sdk/compare/4.0.0...4.0.1
[4.0.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/3.0.0...4.0.0
[3.0.0]: https://github.com/mParticle/mparticle-maui-sdk/compare/08b6a85a91b4f1cf98607e3eb91ccb4b9eea6548...3.0.0
