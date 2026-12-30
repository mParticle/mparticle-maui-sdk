using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace mParticle.MAUI;

/// <summary>
/// Hooks MAUI page and Shell navigation events and forwards normalized routes with unique
/// per-page-instance keys to the native wrapper route reporting SPI.
/// </summary>
internal sealed class AutoScreenTracker
{
    private static readonly int[] AttachRetryDelaysMs = { 50, 100, 200, 500, 1000 };
    private const int MaxAttachRetryAttempts = 30;

    private readonly object _lifecycleLock = new();
    private readonly AutoScreenRouteResolver _resolver = new();
    private readonly AutoScreenTrackingOptions _options;
#if __IOS__
    private readonly Func<string, string, Dictionary<string, string>?, object?, bool, object?, bool> _reportRoute;
#else
    private readonly Func<string, string, Dictionary<string, string>?, object?, bool> _reportRoute;
#endif

    private Application? _attachedApp;
    private Shell? _attachedShell;
    private Timer? _attachRetryTimer;
    private int _attachRetryAttempt;
    private bool _deferredAttachLogged;
    private string? _lastRouteKey;
#if __ANDROID__
    private bool _reportingActiveRoute;
#endif
    private WeakReference<Page>? _pagePoppingToRoot;
    private WeakReference<Page>? _lastNavigatingFromPage;
    private IReadOnlyList<Page> _replacedPages = Array.Empty<Page>();
    private bool _disposed;

    public AutoScreenTracker(
        AutoScreenTrackingOptions? options,
#if __IOS__
        Func<string, string, Dictionary<string, string>?, object?, bool, object?, bool> reportRoute)
#else
        Func<string, string, Dictionary<string, string>?, object?, bool> reportRoute)
#endif
    {
        _options = options ?? new AutoScreenTrackingOptions();
        _reportRoute = reportRoute;
    }

    public bool IsEnabled
    {
        get
        {
            lock (_lifecycleLock)
            {
                return !_disposed && _options.Enabled;
            }
        }
    }

    public void Attach()
    {
        if (!IsEnabled)
        {
            return;
        }

        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(Attach);
            return;
        }

        if (!EnsureAttached())
        {
            ScheduleDeferredAttach();
            return;
        }

        ReportCurrentVisiblePage();
    }

    public void Detach()
    {
        Application? app;
        Shell? shell;
        Page? navigatingFromPage = null;
        Timer? retryTimer;
        lock (_lifecycleLock)
        {
            _disposed = true;
            app = _attachedApp;
            shell = _attachedShell;
            _lastNavigatingFromPage?.TryGetTarget(out navigatingFromPage);
            _lastNavigatingFromPage = null;
            _pagePoppingToRoot = null;
            retryTimer = _attachRetryTimer;
            _attachedApp = null;
            _attachedShell = null;
            _attachRetryTimer = null;
            _attachRetryAttempt = 0;
            _deferredAttachLogged = false;
        }

        retryTimer?.Dispose();
        Volatile.Write(ref _lastRouteKey, null);

        if (app != null || shell != null || navigatingFromPage != null)
        {
            void Unsubscribe()
            {
                if (app != null)
                {
                    app.PageAppearing -= OnPageAppearing;
                }

                if (shell != null)
                {
                    shell.Navigating -= OnShellNavigating;
                    shell.Navigated -= OnShellNavigated;
                }

                if (navigatingFromPage != null)
                {
                    navigatingFromPage.NavigatingFrom -= OnPageNavigatingFrom;
                }
            }

            if (MainThread.IsMainThread)
            {
                Unsubscribe();
            }
            else
            {
                MainThread.BeginInvokeOnMainThread(Unsubscribe);
            }
        }
    }

    public string? GetActiveRouteKey()
    {
        if (!IsEnabled)
        {
            Volatile.Write(ref _lastRouteKey, null);
            return null;
        }

        // Background callers read the last UI-thread key without touching MAUI visual hierarchy objects.
        if (!MainThread.IsMainThread)
        {
            return Volatile.Read(ref _lastRouteKey);
        }

        var activePage = ResolveCurrentVisiblePage();
        if (activePage == null)
        {
            Volatile.Write(ref _lastRouteKey, null);
            return null;
        }

        if (IsContainerPage(activePage) ||
            IsFlyoutMenuPage(activePage) ||
            !AutoScreenRouteResolver.ShouldTrackPage(activePage, IsRouteAllowed))
        {
            Volatile.Write(ref _lastRouteKey, null);
            return null;
        }

        var routeKey = _resolver.GetOrCreateRouteKey(activePage);
#if __ANDROID__
        // MAUI raises Application.PageAppearing after the page's own OnAppearing, so a request
        // made in OnAppearing gets here first. Report the page now so that its ID exists,
        // without calling TrackNavigatingFrom so pending PopToRoot state stays intact.
        return AutoScreenRouteResolver.ResolveAndReportActiveRoute(
            routeKey,
            ref _lastRouteKey,
            ref _reportingActiveRoute,
            () =>
            {
                EnsureShellAttached();
                return ReportPageWithLiveShellRoute(activePage, GetAttachedShell());
            });
#else
        Volatile.Write(ref _lastRouteKey, routeKey);
        return routeKey;
#endif
    }

    private bool EnsureAttached()
    {
        var app = Application.Current;
        Application? previousApp = null;
        var attachApp = false;
        Timer? retryTimer = null;
        var isAttached = false;

        lock (_lifecycleLock)
        {
            if (_disposed || !_options.Enabled)
            {
                return false;
            }

            if (app != null)
            {
                isAttached = true;
                retryTimer = _attachRetryTimer;
                _attachRetryTimer = null;
                _attachRetryAttempt = 0;
                _deferredAttachLogged = false;

                if (!ReferenceEquals(_attachedApp, app))
                {
                    previousApp = _attachedApp;
                    _attachedApp = app;
                    attachApp = true;
                }
            }
        }

        retryTimer?.Dispose();

        if (previousApp != null)
        {
            previousApp.PageAppearing -= OnPageAppearing;
        }

        if (attachApp && app != null)
        {
            app.PageAppearing += OnPageAppearing;
        }

        EnsureShellAttached();
        return isAttached;
    }

    private void ScheduleDeferredAttach(bool fromTimer = false)
    {
        var shouldLog = false;
        var shouldStop = false;
        Timer? retryTimer = null;

        lock (_lifecycleLock)
        {
            if (_disposed || !_options.Enabled || _attachedApp != null)
            {
                return;
            }

            if (!fromTimer && _attachRetryTimer != null)
            {
                return;
            }

            if (_attachRetryAttempt >= MaxAttachRetryAttempts)
            {
                retryTimer = _attachRetryTimer;
                _attachRetryTimer = null;
                _attachRetryAttempt = 0;
                _deferredAttachLogged = false;
                shouldStop = true;
            }
            else
            {
                if (!_deferredAttachLogged)
                {
                    _deferredAttachLogged = true;
                    shouldLog = true;
                }

                var delayIndex = Math.Min(_attachRetryAttempt, AttachRetryDelaysMs.Length - 1);
                var delayMs = AttachRetryDelaysMs[delayIndex];
                _attachRetryAttempt++;

                if (_attachRetryTimer == null)
                {
                    _attachRetryTimer = new Timer(OnAttachRetryTimer, null, delayMs, Timeout.Infinite);
                }
                else
                {
                    _attachRetryTimer.Change(delayMs, Timeout.Infinite);
                }
            }
        }

        if (shouldStop)
        {
            retryTimer?.Dispose();
            System.Diagnostics.Debug.WriteLine("[mParticle MAUI SDK] AutoScreenTracking stopped waiting for Application.Current after max retries.");
            return;
        }

        if (shouldLog)
        {
            System.Diagnostics.Debug.WriteLine("[mParticle MAUI SDK] AutoScreenTracking waiting for Application.Current to attach.");
        }
    }

    private void OnAttachRetryTimer(object? state)
    {
        if (!IsEnabled)
        {
            Timer? retryTimer;
            lock (_lifecycleLock)
            {
                retryTimer = _attachRetryTimer;
                _attachRetryTimer = null;
                _attachRetryAttempt = 0;
                _deferredAttachLogged = false;
            }

            retryTimer?.Dispose();
            return;
        }

        if (Application.Current == null)
        {
            ScheduleDeferredAttach(fromTimer: true);
            return;
        }

        MainThread.BeginInvokeOnMainThread(Attach);
    }

    private void EnsureShellAttached()
    {
        var shell = Shell.Current;
        Shell? previousShell = null;
        var attachShell = false;

        lock (_lifecycleLock)
        {
            if (_disposed || !_options.Enabled)
            {
                return;
            }

            if (!ReferenceEquals(_attachedShell, shell))
            {
                previousShell = _attachedShell;
                _attachedShell = shell;
                attachShell = shell != null;
            }
        }

        if (previousShell != null)
        {
            previousShell.Navigating -= OnShellNavigating;
            previousShell.Navigated -= OnShellNavigated;
        }

        if (attachShell && shell != null)
        {
            shell.Navigating += OnShellNavigating;
            shell.Navigated += OnShellNavigated;
        }
    }

    private void TrackNavigatingFrom(Page page)
    {
        Page? previousPage = null;
        lock (_lifecycleLock)
        {
            if (_disposed || !_options.Enabled)
            {
                return;
            }

            _pagePoppingToRoot = null;
            _lastNavigatingFromPage?.TryGetTarget(out previousPage);
            _lastNavigatingFromPage = new WeakReference<Page>(page);
        }

        if (previousPage != null && !ReferenceEquals(previousPage, page))
        {
            previousPage.NavigatingFrom -= OnPageNavigatingFrom;
        }

        page.NavigatingFrom -= OnPageNavigatingFrom;
        page.NavigatingFrom += OnPageNavigatingFrom;
    }

    private void OnPageNavigatingFrom(object? sender, NavigatingFromEventArgs e)
    {
        if (!IsEnabled)
        {
            if (sender is Page detachedPage)
            {
                detachedPage.NavigatingFrom -= OnPageNavigatingFrom;
            }

            return;
        }

        var poppingPage = e.NavigationType == NavigationType.PopToRoot ? sender as Page : null;
        lock (_lifecycleLock)
        {
            if (_disposed || !_options.Enabled)
            {
                return;
            }

            _pagePoppingToRoot = poppingPage != null ? new WeakReference<Page>(poppingPage) : null;
        }
    }

    private void ReportCurrentVisiblePage()
    {
        var page = ResolveCurrentVisiblePage();
        if (page == null || IsContainerPage(page) || IsFlyoutMenuPage(page))
        {
            return;
        }

        TrackNavigatingFrom(page);
        ReportPageWithLiveShellRoute(page, GetAttachedShell());
    }

    private void OnPageAppearing(object? sender, Page page)
    {
        if (!IsEnabled || page == null)
        {
            return;
        }

        EnsureShellAttached();
        if (IsContainerPage(page) || IsFlyoutMenuPage(page))
        {
            return;
        }

        TrackNavigatingFrom(page);
        ReportPageWithLiveShellRoute(page, GetAttachedShell());
    }

    private void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        var shell = sender as Shell;
        var navigation = shell?.Navigation;
        var target = e.Target?.Location?.OriginalString;
        var currentItem = shell?.CurrentItem;
        var currentSection = currentItem?.CurrentItem;
        var currentContent = currentSection?.CurrentItem;
        IReadOnlyList<Page> pages = navigation?.NavigationStack ?? Array.Empty<Page>();
        IReadOnlyList<string?> shellRoutes = new string?[] { currentItem?.Route, currentSection?.Route, currentContent?.Route };

        if (shell != null &&
            !string.IsNullOrEmpty(target) &&
            AutoScreenRouteResolver.StripQueryAndFragment(target)?.StartsWith("//", StringComparison.Ordinal) == true)
        {
            var (matchedSection, matchedRoutes) = ResolveTargetShellSection(shell, target);
            if (matchedSection != null && matchedRoutes != null)
            {
                shellRoutes = matchedRoutes;
                if (!ReferenceEquals(matchedSection, currentSection))
                {
                    pages = matchedSection.Navigation?.NavigationStack ?? Array.Empty<Page>();
                }
            }
        }

        _replacedPages = pages.TakeLast(AutoScreenRouteResolver.CountReplacedPages(
            ExtractRouteList(pages, startIndex: 1, stopAtPage: null),
            navigation?.ModalStack?.Count ?? 0,
            target,
            shellRoutes)).ToList();
    }

    private static (ShellSection? Section, IReadOnlyList<string?>? ShellRoutes) ResolveTargetShellSection(
        Shell shell,
        string target)
    {
        var currentItem = shell.CurrentItem;
        var currentSection = currentItem?.CurrentItem;
        var sections = new List<ShellSection>();
        var candidates = new List<IReadOnlyList<string?>?>();

        void AddContentCandidates(ShellItem? item, ShellSection? section)
        {
            if (section == null)
            {
                return;
            }

            var preferredContent = section.CurrentItem;
            if (preferredContent != null)
            {
                sections.Add(section);
                candidates.Add(new string?[] { item?.Route, section.Route, preferredContent.Route });
            }

            var contents = section.Items;
            if (contents != null)
            {
                for (var k = 0; k < contents.Count; k++)
                {
                    var content = contents[k];
                    if (content == null || ReferenceEquals(content, preferredContent))
                    {
                        continue;
                    }

                    sections.Add(section);
                    candidates.Add(new string?[] { item?.Route, section.Route, content.Route });
                }
            }

            if (preferredContent == null && (contents == null || contents.Count == 0))
            {
                sections.Add(section);
                candidates.Add(new string?[] { item?.Route, section.Route, null });
            }
        }

        AddContentCandidates(currentItem, currentSection);

        if (shell.Items != null)
        {
            for (var i = 0; i < shell.Items.Count; i++)
            {
                var item = shell.Items[i];
                if (item?.Items == null)
                {
                    continue;
                }

                for (var j = 0; j < item.Items.Count; j++)
                {
                    var section = item.Items[j];
                    if (section == null || ReferenceEquals(section, currentSection))
                    {
                        continue;
                    }

                    AddContentCandidates(item, section);
                }
            }
        }

        var matchIndex = AutoScreenRouteResolver.FindBestMatchingShellPrefixIndex(candidates, target);
        return matchIndex >= 0
            ? (sections[matchIndex], candidates[matchIndex])
            : (null, null);
    }

    private void OnShellNavigated(object? sender, ShellNavigatedEventArgs e)
    {
        _replacedPages = Array.Empty<Page>();
        if (!IsEnabled)
        {
            return;
        }

        var activeShell = sender as Shell ?? GetAttachedShell();
        var page = activeShell != null ? UnwrapPage(activeShell) : ResolveCurrentVisiblePage();
        if (page == null || IsContainerPage(page) || IsFlyoutMenuPage(page))
        {
            return;
        }

        // Compute the route from the same live Shell hierarchy used by OnPageAppearing so both
        // events produce identical (name, routeKey) and native dedupes the second report.
        ReportPageWithLiveShellRoute(page, activeShell);
    }

    private bool ReportPageWithLiveShellRoute(Page page, Shell? shell)
    {
        string? shellRoute = null;
        var isInShellModal = shell != null && IsInModalStack(page, shell);
        if (shell != null && (IsHostedInShell(page, shell) || isInShellModal))
        {
            shellRoute = BuildShellRouteForPage(page, shell);
        }

        return ReportPage(page, shellRoute, shell, isInShellModal);
    }

    private Shell? GetAttachedShell()
    {
        lock (_lifecycleLock)
        {
            return _attachedShell;
        }
    }

    private bool ReportPage(Page page, string? shellRoute, Shell? shell, bool isInShellModal, bool retry = true)
    {
        var screenName = AutoScreenRouteResolver.ResolveScreenName(
            page,
            shellRoute,
            ExtractName,
            IsRouteAllowed);
        if (string.IsNullOrWhiteSpace(screenName))
        {
            Volatile.Write(ref _lastRouteKey, null);
            return false;
        }

        var routeKey = _resolver.GetOrCreateRouteKey(page);
        if (string.IsNullOrEmpty(routeKey))
        {
            return false;
        }

#if __IOS__
        var reported = _reportRoute(
            screenName,
            routeKey,
            null,
            null,
            isInShellModal || IsWindowModalPage(page, shell),
            page.Window?.Handler?.PlatformView);
#else
        var reported = _reportRoute(screenName, routeKey, null, null);
#endif
        Volatile.Write(ref _lastRouteKey, reported ? routeKey : null);
        if (!reported && retry)
        {
            // At launch the first page can appear before the native window exists. Try once more after it does.
            page.Dispatcher?.Dispatch(() =>
            {
                if (!IsEnabled || !ReferenceEquals(ResolveCurrentVisiblePage(), page))
                {
                    return;
                }

                ReportPage(page, shellRoute, shell, shell != null && IsInModalStack(page, shell), retry: false);
            });
        }

        return reported;
    }

    /// <summary>
    /// Builds the route path from the live Shell hierarchy (item, section, content, stack, and
    /// modal routes), mirroring MAUI's <c>ShellNavigationManager.GetNavigationState</c>.
    /// </summary>
    private string? BuildShellRouteForPage(Page page, Shell shell)
    {
        var modalStack = shell.Navigation?.ModalStack;
        var modalIndex = FindContainingModalIndex(page, modalStack);
        if (modalIndex >= 0 && modalStack != null)
        {
            var targetModal = modalStack[modalIndex];
            var targetModalRoute = targetModal != null ? Routing.GetRoute(targetModal) : null;
            if (AutoScreenRouteResolver.IsImplicitShellRoute(targetModalRoute))
            {
                return null;
            }

            var currentItem = shell.CurrentItem;
            var currentSection = currentItem?.CurrentItem;
            var currentContent = currentSection?.CurrentItem;
            var stackRoutes = ExtractRouteList(currentSection?.Navigation?.NavigationStack, startIndex: 1, stopAtPage: null);
            var modalRoutes = ExtractRouteList(modalStack, startIndex: 0, stopAtPage: targetModal);
            return AutoScreenRouteResolver.BuildShellRoutePath(
                currentItem?.Route,
                currentSection?.Route,
                currentContent?.Route,
                stackRoutes,
                modalRoutes);
        }

        if (page.Parent is ShellContent content)
        {
            if (AutoScreenRouteResolver.IsImplicitShellRoute(content.Route))
            {
                return null;
            }

            var section = content.Parent as ShellSection;
            var item = section?.Parent as ShellItem;
            return AutoScreenRouteResolver.BuildShellRoutePath(
                item?.Route,
                section?.Route,
                content.Route);
        }

        var owningSection = FindOwningSection(page, shell, out var foundInStack);
        if (owningSection == null)
        {
            return null;
        }

        var pageRoute = Routing.GetRoute(page);
        if (AutoScreenRouteResolver.IsImplicitShellRoute(pageRoute))
        {
            return null;
        }

        var owningItem = owningSection.Parent as ShellItem;
        var owningContent = owningSection.CurrentItem;
        var pages = owningSection.Navigation?.NavigationStack;
        if (foundInStack && !_replacedPages.Contains(page))
        {
            // The pages that the new page replaces can still be in the stack.
            pages = pages?.Except(_replacedPages).ToList();
        }

        var routes = ExtractRouteList(pages, startIndex: 1, stopAtPage: foundInStack ? page : null);

        if (!foundInStack)
        {
            routes = routes != null ? new List<string?>(routes) : new List<string?>(1);
            routes.Add(pageRoute);
        }

        return AutoScreenRouteResolver.BuildShellRoutePath(
            owningItem?.Route,
            owningSection.Route,
            owningContent?.Route,
            routes);
    }

    private static ShellSection? FindOwningSection(Page page, Shell shell, out bool foundInStack)
    {
        foundInStack = false;
        var currentSection = shell.CurrentItem?.CurrentItem;
        if (SectionStackContains(currentSection, page))
        {
            foundInStack = true;
            return currentSection;
        }

        if (shell.Items != null)
        {
            for (var i = 0; i < shell.Items.Count; i++)
            {
                var item = shell.Items[i];
                if (item?.Items == null)
                {
                    continue;
                }

                for (var j = 0; j < item.Items.Count; j++)
                {
                    var section = item.Items[j];
                    if (ReferenceEquals(section, currentSection))
                    {
                        continue;
                    }

                    if (SectionStackContains(section, page))
                    {
                        foundInStack = true;
                        return section;
                    }
                }
            }
        }

        return currentSection;
    }

    private static bool SectionStackContains(ShellSection? section, Page page)
    {
        var stack = section?.Navigation?.NavigationStack;
        if (stack == null)
        {
            return false;
        }

        // Index 0 is Shell's placeholder for the root ShellContent page.
        for (var i = 1; i < stack.Count; i++)
        {
            if (ReferenceEquals(stack[i], page))
            {
                return true;
            }
        }

        return false;
    }

    private static List<string?>? ExtractRouteList(
        IReadOnlyList<Page>? pages,
        int startIndex,
        Page? stopAtPage)
    {
        if (pages == null || pages.Count <= startIndex)
        {
            return null;
        }

        List<string?>? routes = null;
        for (var i = startIndex; i < pages.Count; i++)
        {
            var entry = pages[i];
            if (entry != null)
            {
                routes ??= new List<string?>();
                routes.Add(Routing.GetRoute(entry));
            }

            if (stopAtPage != null && ReferenceEquals(entry, stopAtPage))
            {
                break;
            }
        }

        return routes;
    }

    private string? ExtractName(object page)
    {
        if (_options.NameExtractor == null || page is not Page mauiPage)
        {
            return null;
        }

        try
        {
            return _options.NameExtractor(mauiPage);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[mParticle MAUI SDK] AutoScreenTracking NameExtractor failed: {ex.GetType().Name}");
            return null;
        }
    }

    private bool IsRouteAllowed(object page)
    {
        if (_options.RouteFilter == null)
        {
            return true;
        }

        if (page is not Page mauiPage)
        {
            return false;
        }

        try
        {
            return _options.RouteFilter(mauiPage);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[mParticle MAUI SDK] AutoScreenTracking RouteFilter failed: {ex.GetType().Name}");
            return false;
        }
    }

    private static bool IsContainerPage(Page page)
    {
        return page is Shell or NavigationPage or TabbedPage or FlyoutPage;
    }

    private static bool IsFlyoutMenuPage(Page page)
    {
        Element? current = page;
        while (current != null)
        {
            if (current.Parent is FlyoutPage flyoutPage && ReferenceEquals(flyoutPage.Flyout, current))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsHostedInShell(Page page, Shell shell)
    {
        Element? current = page;
        while (current != null)
        {
            if (ReferenceEquals(current, shell))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsInModalStack(Page page, Shell shell)
    {
        return FindContainingModalIndex(page, shell.Navigation?.ModalStack) >= 0;
    }

    private static int FindContainingModalIndex(Page page, IReadOnlyList<Page>? modalStack)
    {
        if (modalStack == null || modalStack.Count == 0)
        {
            return -1;
        }

        Element? current = page;
        while (current != null)
        {
            if (current is Page currentPage)
            {
                for (var i = 0; i < modalStack.Count; i++)
                {
                    if (ReferenceEquals(modalStack[i], currentPage))
                    {
                        return i;
                    }
                }
            }

            current = current.Parent;
        }

        return -1;
    }

#if __IOS__
    private static bool IsWindowModalPage(Page page, Shell? shell)
    {
        var root = page.Window?.Page ?? GetApplicationRootPage();
        return root != null &&
            !ReferenceEquals(root, shell) &&
            FindContainingModalIndex(page, root.Navigation?.ModalStack) >= 0;
    }
#endif

    private static Page? GetApplicationRootPage()
    {
        var app = Application.Current;
        if (app == null)
        {
            return null;
        }

        Page? root = app.Windows.Count > 0 ? app.Windows[0]?.Page : null;
        if (root == null)
        {
            #pragma warning disable CS0618
            root = app.MainPage;
            #pragma warning restore CS0618
        }

        return root;
    }

    private Page? ResolveCurrentVisiblePage()
    {
        return UnwrapPage(GetApplicationRootPage());
    }

    private Page? UnwrapPage(Page? page)
    {
        return AutoScreenRouteResolver.UnwrapPageNode(
            page,
            static p =>
            {
                var modalStack = p.Navigation?.ModalStack;
                return modalStack != null && modalStack.Count > 0 ? modalStack[modalStack.Count - 1] : null;
            },
            IsContainerPage,
            p => p switch
            {
                Shell shell => shell.CurrentPage,
                NavigationPage navPage => TopPage(navPage),
                TabbedPage tabbedPage => tabbedPage.CurrentPage,
                FlyoutPage flyoutPage => flyoutPage.Detail,
                _ => null
            });
    }

    // On iOS, MAUI calls OnAppearing on the page below before updating NavigationPage.CurrentPage,
    // and for PopToRootAsync before updating NavigationStack.
    private Page? TopPage(NavigationPage navPage)
    {
        Page? poppingToRoot = null;
        lock (_lifecycleLock)
        {
            _pagePoppingToRoot?.TryGetTarget(out poppingToRoot);
        }

        return AutoScreenRouteResolver.ResolveNavigationTopPage(
            navPage.Navigation?.NavigationStack,
            navPage.CurrentPage,
            navPage.RootPage,
            poppingToRoot);
    }
}
