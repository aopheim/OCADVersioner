using Microsoft.AspNetCore.Components;

namespace OcadViewer.Wasm.Components;

/// <summary>
/// Throws from a component when the address carries <c>?telemetry-test</c>, so the
/// path from a .NET exception to Application Insights can be checked on the real
/// site.
/// </summary>
/// <remarks>
/// <para>
/// A browser error thrown from the console tests only the JavaScript half. This
/// goes the way a real crash does: the renderer logs it at Critical, the telemetry
/// logger picks it up, and it arrives as an exception with a .NET type name and
/// stack. The page shows the usual error bar, as it would for a real crash.
/// </para>
/// <para>
/// The inner exception is there so the stack shows it too. The message is fixed,
/// so the per-tab ration caps how many a tab can send like any other error.
/// </para>
/// </remarks>
public sealed class TelemetryTestTrigger : ComponentBase
{
    public const string QueryKey = "telemetry-test";

    [Inject]
    private NavigationManager Navigation { get; set; }

    protected override void OnInitialized()
    {
        if (IsRequested(Navigation.Uri))
            throw new TelemetryTestException(
                "Telemetry test: thrown on purpose by ?telemetry-test",
                new InvalidOperationException("Telemetry test: inner exception"));
    }

    /// <summary>Whether <paramref name="uri"/> asks for the test.</summary>
    public static bool IsRequested(string uri)
    {
        int start = uri.IndexOf('?');
        if (start < 0)
            return false;

        int end = uri.IndexOf('#', start);
        string query = end < 0 ? uri[(start + 1)..] : uri[(start + 1)..end];

        return query.Split('&').Any(part =>
            part.Split('=')[0].Equals(QueryKey, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Its own type, so the test is easy to find and to filter out.</summary>
public sealed class TelemetryTestException(string message, Exception inner) : Exception(message, inner);
