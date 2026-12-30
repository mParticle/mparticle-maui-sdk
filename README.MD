# mParticle MAUI SDK

This is the repository of the mParticle MAUI SDK, which is compatible with iOS and Android apps.

## Installation

This SDK is distributed via the public NuGet gallery: https://www.nuget.org/packages/mParticle.MAUI/. 

```
dotnet add package mParticle.MAUI
```

All mParticle MAUI packages (`mParticle.MAUI`, `mParticle.Maui.Kits.Rokt`, and `mParticle.Maui.Kits.Rokt.Payments`) are released together and must use the same version; mixing versions is not supported.

### mParticle Singleton

The mParticle.MAUI package contains a class file `MParticle.cs`, which exposes the mParticle API via `MParticle.Instance`.

### Initialization

The SDK must be initialized with your mParticle workspace key and secret prior to use. Initializing in `MauiProgram.CreateMauiApp()` is recommended so the SDK starts before pages load. On iOS, if `Application.Current` does not yet exist at initialization time, `AutoScreenTracker` defers attaching until it is available (retrying up to 30 attempts, about 27 seconds); if `Application.Current` already exists in the `App` constructor before any page is created, it attaches immediately, and missing `UIViewController` lookups are caught safely instead of crashing.

If your app uses the Rokt kit (`mParticle.Maui.Kits.Rokt`), call `RoktKit.Register()` before `MParticle.Instance.Initialize(options)` (required on iOS to register `MPKitRokt`; a no-op on Android). See [`Kits/rokt/README.MD`](Kits/rokt/README.MD) for `RoktEmbeddedViewHandler` registration.

```cs
using mParticle.MAUI;
using Microsoft.Maui.Devices;

namespace MyProject;

public static class MParticleSetup
{
    public static void Initialize()
    {
        // Use the workspace API key and secret for each platform.
        string apiKey = "";
        string apiSecret = "";
        if (DeviceInfo.Current.Platform == DevicePlatform.Android)
        {
            apiKey = "REPLACE ME ANDROID KEY";
            apiSecret = "REPLACE ME ANDROID SECRET";
        }
        else if (DeviceInfo.Current.Platform == DevicePlatform.iOS)
        {
            apiKey = "REPLACE ME IOS KEY";
            apiSecret = "REPLACE ME IOS SECRET";
        }

        // Required before Initialize when using mParticle.Maui.Kits.Rokt:
        // RoktKit.Register();

        MParticle.Instance.Initialize(new MParticleOptions
        {
            ApiKey = apiKey,
            ApiSecret = apiSecret
        });
    }
}
```

### Events

Events are central to many of mParticle's integrations; analytics integrations typically require events, and you can create mParticle Audiences based on the recency and frequency of different events.

#### App Events

App Events represent specific actions that a user has taken in your app. At minimum they require a name and a type, but can also be associated with a free-form dictionary of key/value pairs.

```cs
MParticle.Instance.LogEvent (
        "Hello world", 
        EventType.Navigation, 
        new Dictionary<string, string>{{ "foo", "bar" }}
);
```
#### Commerce Events

The `CommerceEvent` is central to mParticle's eCommerce measurement. `CommerceEvents` can contain many data points but it's important to understand that there are 3 core variations:

- Product-based: Used to measure datapoints associated with one or more products
- Promotion-based: Used to measure datapoints associated with internal promotions or campaigns
- Impression-based: Used to measure interactions with impressions of products and product-listings

Here's an example of a Product-based purchase event:

```cs
Product[] products = new Product[2];
products[0] = new Product("foo name", "foo sku", 42, 2);
products[0].Brand = "foo brand";
products[0].Category = "foo category";
products[0].CouponCode = "foo coupon";

products[1] = new Product("foo name 2", "foo sku 2", 100, 3);
products[1].Brand = "foo brand 2";
products[1].Category = "foo category 2";
products[1].CouponCode = "foo coupon 2";

TransactionAttributes transactionAttributes = new TransactionAttributes("foo transaction id");
transactionAttributes.Revenue = 180;
transactionAttributes.Shipping = 10;
transactionAttributes.Tax = 15;
transactionAttributes.Affiliation = "foo affiliation";
transactionAttributes.CouponCode = "foo coupon code";
CommerceEvent eCommEvent = new CommerceEvent (
    ProductAction.Purchase, 
    products, 
    transactionAttributes
);
MParticle.Instance.LogCommerceEvent(eCommEvent);       
```
#### Screen events

```cs
MParticle.Instance.LogScreen(
    "Test screen",
    new Dictionary<string, string> { { "Test key 1", "Test value 1" } }
);
```

#### Automatic screen tracking

Automatic screen tracking starts with no extra code once the workspace's iOS or Android input has **Automatically Log Screen Views** enabled in mParticle (**Setup → Inputs → Platforms → Advanced Settings**). Requires mParticle Android SDK `6.3.0+` and iOS SDK `9.11.0+` (bundled with this MAUI SDK release).

To opt out or customize tracking on the app side, configure `MParticleOptions.AutoScreenTracking` (where `Enabled` defaults to `true`):

```cs
MParticle.Instance.Initialize(new MParticleOptions()
{
    ApiKey = apiKey,
    ApiSecret = apiSecret,
    AutoScreenTracking = new AutoScreenTrackingOptions
    {
        Enabled = true,
        RouteFilter = page => page is not MyIgnoredPage,
        NameExtractor = page => page switch
        {
            MyCheckoutPage => "Checkout",
            MySettingsPage => "Settings",
            _ => null
        }
    }
});
```

- **What is tracked:**
  - `Shell`, `NavigationPage`, `TabbedPage`, and `FlyoutPage` navigation, as well as modal pages.
  - Container pages (`Shell`, `NavigationPage`, `TabbedPage`, `FlyoutPage`) and the `FlyoutPage` menu (`Flyout`) page are skipped.
  - Pages inside a modal `NavigationPage` are tracked individually (the `NavigationPage` container is skipped; if a Shell modal `NavigationPage` has an explicit route, that route is used in the standard naming precedence after `NameExtractor` and `[MParticleScreen]` and before the page type name).
- **Screen naming and exclusions:**
  - Names resolve in order: `NameExtractor`, `[MParticleScreen("...")]`, normalized Shell route, and finally the page type name.
  - Annotate pages with `[MParticleNoTrack]` to exclude them from tracking. Both `[MParticleNoTrack]` and `[MParticleScreen]` use `Inherited = false`, so subclasses are not affected unless annotated directly.
- **What is sent:**
  - Query strings, parameters (`?...`), and fragments (`#...`) are stripped from Shell routes and `NameExtractor` output (static `[MParticleScreen]` values are trimmed and sent as written).
  - Numeric, UUID (hyphenated and 32-hex compact), email-like (containing `@`, including percent-encoded `%40`), phone-like, and date-like Shell path segments (6 or more ASCII digits with only `-`, `.`, `_`, `+`, `(`, `)`, or spaces) are masked as `:id`.
  - `NameExtractor` output is sent as is (trimmed, with query and fragment stripped). Use a fixed type-to-name mapping instead of dynamic values such as `page.Title`, which can hold names or order numbers.
- **Rokt placements:** `SelectPlacements` automatically carries the active page's `screen_view_id` (via its per-page-instance `routeKey`) for tracked pages; excluded pages send an unkeyed placement request. Request offers when the app is active again rather than while it is in the background; on iOS, an offer requested in the background may have no automatic `screen_view_id`, and the sheet can report ready in the background and fail to display when returning to the foreground. In a Shell app on iOS, an offer requested in `OnAppearing` while a full-screen modal closes may also have no automatic `screen_view_id`. Request it after the modal has closed. For embedded placements, call `SelectPlacements` after the `RoktEmbeddedView` has loaded (for example, in its `Loaded` event or after `HandlerChanged`) rather than in the page's first `OnAppearing`; an embedded view whose native handler or platform view is not ready yet is skipped, with a warning logged at `LogLevel.WARNING` and above.
- **Manual logging:** Calling `LogScreen` manually turns automatic screen views off for that app version.
- **Android R8:** If your app enables R8 shrinking (`AndroidLinkTool=r8`), confirm that automatic screen tracking and keyed placements still work in Release builds, or add keep rules as needed.
- **Troubleshooting:** Nothing is logged automatically when:
  - The workspace input's **Automatically Log Screen Views** flag is off (configuration is cached by the native SDK, so reinstall the app after enabling it).
  - `AutoScreenTrackingOptions.Enabled` is `false`.
  - A manual screen event latch has been set for the current app version.
  - The SDK was initialized long before `Application.Current` existed (the attach retry stops after 30 attempts, about 27 seconds).

### Identity

Version 3 of the MParticle MAUI SDK supports the full range of Identity Sync features. For more indepth information about MParticle's Identity features, checkout either the [Android docs](http://docs.mparticle.com/developers/sdk/android/identity/) or the [iOS docs](http://docs.mparticle.com/developers/sdk/ios/identity) on the topic


#### Accessing IdentityApi

To get a reference to the IdentityApi

```cs
var identityApi = MParticle.Instance.Identity;
```

#### Updating Identities 


User identities allow you to associate specific identifiers with the current user: 

```cs
identityApi.CurrentUser.UserIdentities.Add(UserIdentity.CustomerId, "customerId");
identityApi.CurrentUser.UserIdentities.Remove(UserIdentity.Email);

identityApi.Modify(new IdentityApiRequest(identity.CurrentUser));
```

or

```cs
identityApi.Modify(new IdentityApiRequest() 
                {
                    UserIdentities = new Dictionary<UserIdentity, string>()
                    {
                        { UserIdentity.CustomerId, "" }
                    }
                });
```

In addition to this, the underlying iOS and Android SDKs will automatically collect device IDs.

#### User Attributes

User attributes allow for free form description of a user for segmentation and analytics:

```cs
identityApi.CurrentUser.UserAttributes.Add("foo attribute", "bar value");
```

```cs
identityApi.CurrentUser.SetUserTag("foo tag");
```

```cs
identityApi.CurrentUser.UserAttributes.Remove("foo attribute");
```

#### Identity Change Callbacks

Since the IdentityApi calls `identify`, `login()`, `logout()`, and `modify` are asynchronous, you can register a callback for the results of the request

```
 identityApi.Logout()
         .AddSuccessListener(success => Console.WriteLine(success.User.UserAttributes))
         .AddFailureListener(failure => Console.WriteLine("HttpCode = " + failure.HttpCode + "/nErrors = " + failure.Errors));
```

#### User Aliasing

When a new User is returned through and IdentityApi request, you may want to transition the SDK and data from the previous user to the new user.

```
identityApi.Login(new IdentityApiRequest()
            {
                UserAliasHandler = (previousUser, newUser) => 
                {
                    // do some stuff, but for example:
                    var persistentAttribute = "persistent user attribute";
                    if (previousUser.UserAttributes.ContainsKey(persistentAttribute))
                    {
                        newUser.UserAttributes.Add(persistentAttribute, previousUser.UserAttributes.GetValueOrDefault(persistentAttribute));
                    }
                }
            });
```

## Kit Integrations

While most of mParticle's integration are server side, several require additional client side libraries called kits. An mParticle Kit is composed of a class that typically wraps a 3rd-party SDK, and maps the mParticle API onto a that SDK's API.

**Android**

1. Create a new MAUI Android binding project
2. Find the required Kit aar/artifact by navigating to the [mParticle Core repository](https://github.com/mParticle/mparticle-android-sdk#kits), which links to all kits on Maven Central.
3. Download the aar file directly from Maven Central.
2. Add the `.aar` file to the Jars folder and set the build action to LibraryProjectZip.
3. View the `POM` of the kit Maven artifact to see if it specifies a transitive dependency. Most kits specify a transitive dependency on a 3rd-party SDK.
3. Download the `.jar` or `.aar` file of the transitive dependency:
   * If this file is a jar, you can add to the same binding project in the Jars folder and set the build action to EmbeddedReferenceJar.
   * If the file is an aar, another binding project must be made and referenced by the kit binding project. (This is due to a limiting of MAUI bindings).
4. Reference the binding project in your main MAUI application.

To verify that the kit was successfully detected, look for a string that matches "[Service Provider Name] kit detected" so for instance "AppsFlyer Detected"

**iOS**

1. Compile a static version of the kit library that targets i386 and x86_64. All our kits are open source [located here](https://github.com/mparticle-integrations).
2. Compile or retrieve a static version of the service provider's library
3. You can add these as NativeReferences to your MAUI iOS application

## Building this project

If you do not use NuGet in your MAUI project, you can build this project manually:

1. Run the `build.sh` script from a macOS terminal (or on Windows, run the individual commands contained within).

## Testing install referrer on Android

In order for attribution, deep linking, and many other integrations to work properly, add the mParticle `ReferrerReceiver` to your manifest file within the `<application>` tag. The mParticle SDK will collect any campaign referral information and automatically forward it to kits (such as AppsFlyer, Kochava, and Adjust) and server-side integrations.

```xml
<receiver android:name="com.mparticle.ReferrerReceiver" android:exported="true">
    <intent-filter>
        <action android:name="com.android.vending.INSTALL_REFERRER"/>
    </intent-filter>
</receiver>
```

To test if the install referrer is working, run the following in the terminal: 
`adb shell`
`am broadcast -a com.android.vending.INSTALL_REFERRER -n com.companyname.SampleAndroid/com.mparticle.ReferrerReceiver --es "referrer" "utm_source=test_source\&utm_medium=test_medium\&utm_term=test_term\&utm_content=test_content\&utm_campaign=test_name"`

Then go to the mParticle Live Stream, click on the Android - Batch, click View Event and you should see your value in the device info.

## Developers

Prerequisites:
- [Android](https://developer.android.com/studio) additionally ensuring you have an emulator setup
- [XCode](https://developer.apple.com/xcode) additionally ensuring you have a simulator setup
- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), at the version pinned in [`global.json`](global.json)
- Nuget - `brew install nuget`
- Maui workload - `dotnet workload install maui`

Once you have installed the pre-requistes run `dotnet restore` to finish installing all required dependencies.

For the rest of the run commands you can find them [here](.cursor/rules/build-and-test.mdc). For day to day running and testing you should run using the Sample App on the platform of your choice.

## License

[Apache License 2.0](http://www.apache.org/licenses/LICENSE-2.0)
