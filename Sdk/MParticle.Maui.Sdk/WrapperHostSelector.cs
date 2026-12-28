using System;
using System.Runtime.ExceptionServices;

namespace mParticle.MAUI;

/// <summary>
/// Selects the platform host view controller for automatic wrapper route reports.
/// </summary>
internal static class WrapperHostSelector
{
    /// <summary>
    /// Picks the root controller from the reporting page's own window first, falling back to the
    /// current controller's window only when it belongs to the same scene (or when no reporting
    /// window exists). Never selects a different scene's window.
    /// </summary>
    public static TController? PickWindowRoot<TWindow, TController>(
        TWindow? reportingWindow,
        TWindow? currentWindow,
        Func<TWindow, bool> isNormalVisibleWindow,
        Func<TWindow, TController?> getRootController,
        Func<TWindow, TWindow, bool> isSameScene)
        where TWindow : class
        where TController : class
    {
        if (reportingWindow != null && isNormalVisibleWindow(reportingWindow))
        {
            var reportingRoot = getRootController(reportingWindow);
            if (reportingRoot != null)
            {
                return reportingRoot;
            }
        }

        if (currentWindow != null &&
            !ReferenceEquals(currentWindow, reportingWindow) &&
            (reportingWindow == null || isSameScene(reportingWindow, currentWindow)) &&
            isNormalVisibleWindow(currentWindow))
        {
            return getRootController(currentWindow);
        }

        return null;
    }

    /// <summary>
    /// Selects the iOS host view controller for an automatic wrapper route.
    /// Non-modal pages use the reporting window's root controller so a closing modal cannot become
    /// the host of the page below it. Modal pages keep the current controller so native tracking
    /// does not treat them as covered by themselves.
    /// </summary>
    public static T? SelectIosHostController<T>(
        bool preferRootController,
        Func<T?> getCurrentController,
        Func<T?, T?> getWindowRootController,
        Func<T, bool> isPresentedModal) where T : class
    {
        if (!preferRootController)
        {
            return getCurrentController();
        }

        T? current = null;
        ExceptionDispatchInfo? currentError = null;
        try
        {
            current = getCurrentController();
        }
        catch (Exception ex)
        {
            currentError = ExceptionDispatchInfo.Capture(ex);
        }

        var root = getWindowRootController(current);
        if (root != null)
        {
            return root;
        }

        currentError?.Throw();

        // Do not fall back to a presented or dismissing modal controller for a non-modal page.
        return current != null && !isPresentedModal(current) ? current : null;
    }
}
