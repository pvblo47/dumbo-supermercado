namespace Dumbo.Application.Reports;

/// <summary>
/// Decide when a daily report cut is due, always in Chilean local time.
/// </summary>
public static class ReportSchedule
{
    private const int DueHour = 3;
    private static readonly TimeZoneInfo Chile = TimeZoneInfo.FindSystemTimeZoneById("America/Santiago");

    public static DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, Chile));

    /// <summary>
    /// Returns the exclusive UTC sales limit of the pending cut, or null when the latest cut already covers it.
    /// Skipped nights need a single cut because every cut recalculates the whole history.
    /// </summary>
    public static DateTime? PendingCutoff(DateTime nowUtc, DateTime? lastCutoffUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Chile);
        var midnight = local.Hour >= DueHour ? local.Date : local.Date.AddDays(-1);
        // Chile starts daylight saving at midnight, so that day begins at 01:00.
        if (Chile.IsInvalidTime(midnight))
            midnight = midnight.AddHours(1);

        var cutoff = TimeZoneInfo.ConvertTimeToUtc(midnight, Chile);
        return lastCutoffUtc is null || lastCutoffUtc < cutoff ? cutoff : null;
    }
}
