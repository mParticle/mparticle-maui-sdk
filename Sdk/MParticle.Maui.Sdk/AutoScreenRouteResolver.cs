using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace mParticle.MAUI;

/// <summary>
/// Overrides the automatically tracked screen name for a MAUI page type.
/// </summary>
/// <remarks>
/// Uses <c>Inherited = false</c>, so subclasses of an annotated page type do not inherit this
/// override and must apply the attribute directly.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class MParticleScreenAttribute : Attribute
{
    public string ScreenName { get; }

    public MParticleScreenAttribute(string screenName)
    {
        ScreenName = screenName;
    }
}

/// <summary>
/// Excludes a MAUI page type from automatic screen tracking.
/// </summary>
/// <remarks>
/// Uses <c>Inherited = false</c>, so subclasses of an excluded page type are still tracked unless
/// annotated directly.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class MParticleNoTrackAttribute : Attribute
{
}

/// <summary>
/// Pure route-key assignment, naming precedence, live Shell route formatting, and route
/// normalization helpers shared by automatic screen tracking and unit tests.
/// </summary>
internal sealed class AutoScreenRouteResolver
{
    private static long _nextRouteId;
    private readonly ConditionalWeakTable<object, string> _pageRouteKeys = new();

    public string? GetOrCreateRouteKey(object? page)
    {
        if (page == null)
        {
            return null;
        }

        return _pageRouteKeys.GetValue(
            page,
            _ => $"maui-page-{Interlocked.Increment(ref _nextRouteId)}");
    }

    /// <summary>
    /// Ensures <paramref name="routeKey"/> is reported before returning it. Skips re-entry
    /// by returning <c>null</c> without changing <paramref name="lastRouteKey"/>, returns
    /// <c>null</c> for null or empty keys or when <paramref name="report"/> returns
    /// <c>false</c>, and writes <paramref name="lastRouteKey"/> to match the outcome.
    /// </summary>
    public static string? ResolveAndReportActiveRoute(
        string? routeKey,
        ref string? lastRouteKey,
        ref bool isReportingActiveRoute,
        Func<bool> report)
    {
        if (isReportingActiveRoute)
        {
            return null;
        }

        if (string.IsNullOrEmpty(routeKey))
        {
            Volatile.Write(ref lastRouteKey, null);
            return null;
        }

        if (string.Equals(routeKey, Volatile.Read(ref lastRouteKey), StringComparison.Ordinal))
        {
            return routeKey;
        }

        isReportingActiveRoute = true;
        try
        {
            var reported = report();
            Volatile.Write(ref lastRouteKey, reported ? routeKey : null);
            return reported ? routeKey : null;
        }
        finally
        {
            isReportingActiveRoute = false;
        }
    }

    public static bool ShouldTrackPage(object? page, Func<object, bool>? routeFilter)
    {
        if (page == null)
        {
            return false;
        }

        if (page.GetType().IsDefined(typeof(MParticleNoTrackAttribute), inherit: false))
        {
            return false;
        }

        if (routeFilter != null && !routeFilter(page))
        {
            return false;
        }

        return true;
    }

    public static string? ResolveScreenName(
        object? page,
        string? shellRoute,
        Func<object, string?>? nameExtractor,
        Func<object, bool>? routeFilter)
    {
        if (!ShouldTrackPage(page, routeFilter))
        {
            return null;
        }

        return ResolveScreenNameForAllowedPage(page!, shellRoute, nameExtractor);
    }

    public static string? ResolveExplicitScreenName(
        object page,
        Func<object, string?>? nameExtractor)
    {
        if (nameExtractor != null)
        {
            var extracted = StripQueryAndFragment(nameExtractor(page));
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                return extracted;
            }
        }

        var screenAttr = (MParticleScreenAttribute?)Attribute.GetCustomAttribute(
            page.GetType(),
            typeof(MParticleScreenAttribute),
            inherit: false);
        if (screenAttr != null && !string.IsNullOrWhiteSpace(screenAttr.ScreenName))
        {
            return screenAttr.ScreenName.Trim();
        }

        return null;
    }

    public static string ResolveScreenNameForAllowedPage(
        object page,
        string? shellRoute,
        Func<object, string?>? nameExtractor)
    {
        var explicitName = ResolveExplicitScreenName(page, nameExtractor);
        if (!string.IsNullOrWhiteSpace(explicitName))
        {
            return explicitName;
        }

        var normalizedRoute = NormalizeShellRoute(shellRoute);
        if (!string.IsNullOrWhiteSpace(normalizedRoute))
        {
            return normalizedRoute;
        }

        return page.GetType().Name;
    }

    public static bool IsImplicitShellRoute(string? route)
    {
        var stripped = StripQueryAndFragment(route);
        if (string.IsNullOrWhiteSpace(stripped))
        {
            return true;
        }

        var start = 0;
        while (start < stripped.Length && (stripped[start] == '/' || char.IsWhiteSpace(stripped[start])))
        {
            start++;
        }

        return start >= stripped.Length ||
               stripped.AsSpan(start).StartsWith("IMPL_", StringComparison.Ordinal) ||
               stripped.AsSpan(start).StartsWith("D_FAULT_", StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds a normalized Shell route path from live hierarchy segments (item, section, content,
    /// stack, and modal routes), skipping implicit <c>IMPL_</c> and <c>D_FAULT_</c> segments and
    /// collapsing leading stack or modal segments that repeat the path built so far.
    /// </summary>
    public static string? BuildShellRoutePath(
        string? itemRoute,
        string? sectionRoute,
        string? contentRoute,
        IReadOnlyList<string?>? stackRoutes = null,
        IReadOnlyList<string?>? modalRoutes = null)
    {
        var segments = new List<string>();
        AddExplicitRoute(segments, itemRoute);
        AddExplicitRoute(segments, sectionRoute);
        AddExplicitRoute(segments, contentRoute);
        AddCollapsedRoutes(segments, stackRoutes);
        AddCollapsedRoutes(segments, modalRoutes);

        if (segments.Count == 0)
        {
            return null;
        }

        return NormalizeShellRoute("/" + string.Join('/', segments));
    }

    /// <summary>
    /// How many pages a relative navigation such as <c>../step2</c> or an absolute Shell navigation
    /// such as <c>//main/movies/confirm</c> replaces. For relative targets, each <c>..</c> closes an open
    /// modal first. Shell keeps a page that the target names again. 0 when no new page comes.
    /// </summary>
    public static int CountReplacedPages(
        IReadOnlyList<string?>? routes,
        int openModals,
        string? target,
        IReadOnlyList<string?>? shellRoutes = null)
    {
        var stripped = StripQueryAndFragment(target);
        var segments = stripped?.Split('/', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
        if (routes == null || routes.Count == 0 || segments.Length == 0)
        {
            return 0;
        }

        if (stripped!.StartsWith("//", StringComparison.Ordinal))
        {
            var skip = CountMatchingShellPrefix(shellRoutes, segments);
            var matchedPrefix = new List<string>(skip);
            for (var i = 0; i < skip; i++)
            {
                matchedPrefix.Add(segments[i]);
            }

            var kept = skip;
            var replaced = routes.Count;
            foreach (var route in routes)
            {
                var routeSegments = SplitExplicitRoute(route);
                if (routeSegments == null)
                {
                    break;
                }

                var start = 0;
                if (!StartsWithSegments(segments, kept, routeSegments, 0))
                {
                    var overlap = FindLongestOverlap(matchedPrefix, routeSegments);
                    if (overlap >= routeSegments.Length)
                    {
                        overlap = routeSegments.Length - 1;
                    }

                    if (overlap <= 0 || !StartsWithSegments(segments, kept, routeSegments, overlap))
                    {
                        break;
                    }

                    start = overlap;
                }

                for (var i = start; i < routeSegments.Length; i++)
                {
                    matchedPrefix.Add(routeSegments[i]);
                    kept++;
                }

                replaced--;
            }

            return kept < segments.Length ? replaced : 0;
        }

        var pops = segments.TakeWhile(segment => segment == "..").Count();
        var pushed = string.Concat(segments.Skip(pops).Select(segment => segment + "/"));
        pops -= openModals;
        if (pops <= 0 || pops > routes.Count)
        {
            return 0;
        }

        foreach (var route in routes.Skip(routes.Count - pops))
        {
            if (!pushed.StartsWith(route + "/", StringComparison.Ordinal))
            {
                break;
            }

            pushed = pushed.Substring(route!.Length + 1);
            pops--;
        }

        return pushed.Length > 0 ? pops : 0;
    }

    /// <summary>
    /// Selects the Shell hierarchy candidate (<c>item</c>, <c>section</c>, <c>content</c>) that
    /// matches the longest leading prefix of an absolute <paramref name="target"/> route. On ties,
    /// the first candidate with the highest non-zero score wins. Returns -1 for relative routes
    /// or when no candidate matches.
    /// </summary>
    public static int FindBestMatchingShellPrefixIndex(
        IReadOnlyList<IReadOnlyList<string?>?>? candidates,
        string? target)
    {
        if (candidates == null || candidates.Count == 0)
        {
            return -1;
        }

        var stripped = StripQueryAndFragment(target);
        if (stripped == null || !stripped.StartsWith("//", StringComparison.Ordinal))
        {
            return -1;
        }

        var segments = stripped.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return -1;
        }

        var bestIndex = -1;
        var bestScore = 0;
        for (var i = 0; i < candidates.Count; i++)
        {
            var score = CountMatchingShellPrefix(candidates[i], segments);
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private static int CountMatchingShellPrefix(IReadOnlyList<string?>? shellRoutes, string[] segments)
    {
        if (shellRoutes == null)
        {
            return 0;
        }

        var prefix = new List<string>();
        for (var i = 0; i < shellRoutes.Count; i++)
        {
            AddExplicitRoute(prefix, shellRoutes[i]);
        }

        var matched = 0;
        var prefixIndex = 0;
        while (matched < segments.Length && prefixIndex < prefix.Count)
        {
            var found = -1;
            for (var i = prefixIndex; i < prefix.Count; i++)
            {
                if (string.Equals(prefix[i], segments[matched], StringComparison.Ordinal))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                break;
            }

            prefixIndex = found + 1;
            matched++;
        }

        return matched;
    }

    private static bool StartsWithSegments(string[] haystack, int offset, string[] needle, int needleOffset)
    {
        var count = needle.Length - needleOffset;
        if (offset + count > haystack.Length)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (!string.Equals(haystack[offset + i], needle[needleOffset + i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public static string? StripQueryAndFragment(string? rawRoute)
    {
        if (string.IsNullOrWhiteSpace(rawRoute))
        {
            return null;
        }

        var trimmed = rawRoute.Trim();
        var queryIndex = trimmed.IndexOf('?');
        var fragmentIndex = trimmed.IndexOf('#');
        var cutIndex = -1;

        if (queryIndex >= 0 && fragmentIndex >= 0)
        {
            cutIndex = Math.Min(queryIndex, fragmentIndex);
        }
        else if (queryIndex >= 0)
        {
            cutIndex = queryIndex;
        }
        else if (fragmentIndex >= 0)
        {
            cutIndex = fragmentIndex;
        }

        var stripped = cutIndex >= 0 ? trimmed.Substring(0, cutIndex).Trim() : trimmed;
        return string.IsNullOrWhiteSpace(stripped) ? null : stripped;
    }

    public static string? NormalizeShellRoute(string? rawRoute)
    {
        var stripped = StripQueryAndFragment(rawRoute);
        if (string.IsNullOrWhiteSpace(stripped))
        {
            return null;
        }

        var path = stripped.Trim('/').Trim();
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        for (var i = 0; i < segments.Length; i++)
        {
            segments[i] = MaskSensitiveSegment(segments[i]);
        }

        return "/" + string.Join('/', segments);
    }

    /// <summary>
    /// Walks modal and container pages to the active visible leaf page, guarding against cycles
    /// (for example when MAUI points a modal page's <c>Navigation.ModalStack</c> at itself).
    /// </summary>
    public static T? UnwrapPageNode<T>(
        T? page,
        Func<T, T?> getModalTop,
        Func<T, bool> isContainer,
        Func<T, T?> getContainerChild) where T : class
    {
        var visited = new HashSet<T>(ReferenceEqualityComparer.Instance);
        while (page != null)
        {
            if (!visited.Add(page))
            {
                return null;
            }

            var modalPage = getModalTop(page);
            if (modalPage != null && !visited.Contains(modalPage))
            {
                page = modalPage;
                continue;
            }

            if (isContainer(page))
            {
                page = getContainerChild(page);
                continue;
            }

            return page;
        }

        return null;
    }

    public static T? ResolveNavigationTopPage<T>(
        IReadOnlyList<T?>? navigationStack,
        T? currentPage,
        T? rootPage,
        T? pagePoppingToRoot) where T : class
    {
        var top = navigationStack != null && navigationStack.Count > 0
            ? navigationStack[navigationStack.Count - 1] ?? currentPage
            : currentPage;
        return top != null && ReferenceEquals(top, pagePoppingToRoot) ? rootPage : top;
    }

    /// <summary>
    /// Resolves a platform host from an explicit instance or fallback provider, returning
    /// <c>null</c> with only the exception type name if the provider throws (for example before a
    /// native window or root view controller exists during startup).
    /// </summary>
    public static T? ResolveHost<T>(
        object? host,
        Func<T?> getCurrentHost,
        out string? errorType,
        out bool invalidHost) where T : class
    {
        errorType = null;
        invalidHost = false;

        if (host != null)
        {
            if (host is T typedHost)
            {
                return typedHost;
            }

            invalidHost = true;
            return null;
        }

        try
        {
            return getCurrentHost();
        }
        catch (Exception ex)
        {
            errorType = ex.GetType().Name;
            return null;
        }
    }

    private static void AddCollapsedRoutes(List<string> segments, IReadOnlyList<string?>? routes)
    {
        if (routes == null)
        {
            return;
        }

        for (var i = 0; i < routes.Count; i++)
        {
            AddCollapsedRoute(segments, routes[i]);
        }
    }

    private static void AddExplicitRoute(List<string> segments, string? route)
    {
        var parts = SplitExplicitRoute(route);
        if (parts == null)
        {
            return;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            segments.Add(parts[i]);
        }
    }

    private static void AddCollapsedRoute(List<string> segments, string? route)
    {
        var incoming = SplitExplicitRoute(route);
        if (incoming == null)
        {
            return;
        }

        var overlap = FindLongestOverlap(segments, incoming);
        // Preserve at least the leaf segment so recursive pushes of the same route stay distinct.
        if (overlap >= incoming.Length)
        {
            overlap = incoming.Length - 1;
        }

        for (var i = overlap; i < incoming.Length; i++)
        {
            segments.Add(incoming[i]);
        }
    }

    private static int FindLongestOverlap(IReadOnlyList<string> existing, string[] incoming)
    {
        var m = incoming.Length;
        var n = existing.Count;
        if (m == 0 || n == 0)
        {
            return 0;
        }

        var lps = new int[m];
        for (var i = 1; i < m; i++)
        {
            var len = lps[i - 1];
            while (len > 0 && !string.Equals(incoming[i], incoming[len], StringComparison.Ordinal))
            {
                len = lps[len - 1];
            }

            if (string.Equals(incoming[i], incoming[len], StringComparison.Ordinal))
            {
                len++;
            }

            lps[i] = len;
        }

        var matched = 0;
        var start = Math.Max(0, n - m);
        for (var i = start; i < n; i++)
        {
            while (matched > 0 && !string.Equals(existing[i], incoming[matched], StringComparison.Ordinal))
            {
                matched = lps[matched - 1];
            }

            if (string.Equals(existing[i], incoming[matched], StringComparison.Ordinal))
            {
                matched++;
                if (matched == m && i < n - 1)
                {
                    matched = lps[matched - 1];
                }
            }
        }

        return matched;
    }

    private static string[]? SplitExplicitRoute(string? route)
    {
        if (IsImplicitShellRoute(route))
        {
            return null;
        }

        var stripped = StripQueryAndFragment(route);
        if (string.IsNullOrWhiteSpace(stripped))
        {
            return null;
        }

        var rawParts = stripped.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        List<string>? parts = null;
        for (var i = 0; i < rawParts.Length; i++)
        {
            var part = rawParts[i].Trim();
            if (part.Length == 0)
            {
                continue;
            }

            parts ??= new List<string>(rawParts.Length);
            parts.Add(part);
        }

        return parts != null && parts.Count > 0 ? parts.ToArray() : null;
    }

    private static string MaskSensitiveSegment(string segment)
    {
        var decoded = Uri.UnescapeDataString(segment);
        if (IsAllAsciiDigits(decoded) ||
            Guid.TryParseExact(decoded, "D", out _) ||
            (decoded.Length == 32 && Guid.TryParseExact(decoded, "N", out _)) ||
            decoded.Contains('@') ||
            IsPhoneOrDateLike(decoded))
        {
            return ":id";
        }

        return segment;
    }

    private static bool IsPhoneOrDateLike(string value)
    {
        var digitCount = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c >= '0' && c <= '9')
            {
                digitCount++;
            }
            else if (c != '-' && c != '.' && c != '_' && c != '+' && c != '(' && c != ')' && c != ' ')
            {
                return false;
            }
        }

        return digitCount >= 6;
    }

    private static bool IsAllAsciiDigits(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return true;
    }
}
