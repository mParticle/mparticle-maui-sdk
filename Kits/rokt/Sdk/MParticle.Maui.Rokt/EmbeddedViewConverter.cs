using System;
using System.Collections.Generic;

namespace mParticle.MAUI.Rokt;

/// <summary>
/// Converts cross-platform embedded view maps to native platform view maps, reporting
/// unresolvable entries to a warning callback when one is supplied.
/// </summary>
internal static class EmbeddedViewConverter
{
    /// <summary>
    /// Converts <paramref name="embeddedViews"/> to a native view dictionary, invoking
    /// <paramref name="warn"/> (when non-null) for each entry that cannot be resolved.
    /// </summary>
    internal static Dictionary<string, TNative>? Convert<TView, TNative>(
        IDictionary<string, TView>? embeddedViews,
        Func<TView, object?> getHandler,
        Func<TView, object?> getPlatformView,
        Action<string>? warn,
        bool allowDuplicateKeys)
        where TView : class
        where TNative : class
    {
        if (embeddedViews == null || embeddedViews.Count == 0)
        {
            return null;
        }

        var result = new Dictionary<string, TNative>();
        var index = 0;
        foreach (var kvp in embeddedViews)
        {
            var entryIndex = index++;
            var view = kvp.Value;
            if (view == null)
            {
                EmitWarning(
                    warn,
                    $"[mParticle MAUI SDK] Warning: Skipping embedded view at index {entryIndex} because the view instance is null.");
                continue;
            }

            if (getHandler(view) == null)
            {
                EmitWarning(
                    warn,
                    $"[mParticle MAUI SDK] Warning: Skipping embedded view at index {entryIndex} because its handler is not ready yet. Register RoktEmbeddedViewHandler and call SelectPlacements after the view has loaded (for example, in Loaded or after HandlerChanged, not the page's first OnAppearing).");
                continue;
            }

            var platformView = getPlatformView(view);
            if (platformView == null)
            {
                EmitWarning(
                    warn,
                    $"[mParticle MAUI SDK] Warning: Skipping embedded view at index {entryIndex} because its native view is not ready yet. Call SelectPlacements after the view has loaded (for example, in Loaded or after HandlerChanged, not the page's first OnAppearing).");
                continue;
            }

            if (platformView is TNative nativeView)
            {
                if (allowDuplicateKeys)
                {
                    result[kvp.Key] = nativeView;
                }
                else
                {
                    result.Add(kvp.Key, nativeView);
                }
            }
            else
            {
                EmitWarning(
                    warn,
                    $"[mParticle MAUI SDK] Warning: Skipping embedded view at index {entryIndex} because its platform view ({platformView.GetType().Name}) is not a native RoktEmbeddedView. Register RoktEmbeddedViewHandler for RoktEmbeddedView.");
            }
        }

        return result.Count > 0 ? result : null;
    }

    private static void EmitWarning(Action<string>? warn, string message)
    {
        if (warn == null)
        {
            return;
        }

        try
        {
            warn(message);
        }
        catch (Exception)
        {
            // Warning delivery must not abort placement conversion.
        }
    }
}
