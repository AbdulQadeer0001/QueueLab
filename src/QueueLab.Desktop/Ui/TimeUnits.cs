using System.Globalization;
using Avalonia.Controls;
using QueueLab.Core.Common;

namespace QueueLab.Desktop.Ui;

/// <summary>
/// The app-wide display unit. The engine and all stored results stay in minutes;
/// values are converted only when they are typed in, shown or exported.
/// </summary>
internal static class TimeUnits
{
    public static bool Hours { get; private set; }

    public static event Action? Changed;

    public static void Set(bool hours)
    {
        if (hours != Hours)
        {
            Hours = hours;
            Changed?.Invoke();
        }
    }

    public static string Short => Hours ? "hr" : "min";

    public static string PerShort => "/" + Short;

    public static string Long => Hours ? "hours" : "minutes";

    /// <summary>A duration held in minutes, in the selected unit.</summary>
    public static double Time(double minutes) => Hours ? minutes / 60.0 : minutes;

    public static double? Time(double? minutes) => minutes.HasValue ? Time(minutes.Value) : null;

    /// <summary>A per-minute rate, in the selected unit.</summary>
    public static double Rate(double perMinute) => Hours ? perMinute * 60.0 : perMinute;

    public static double? Rate(double? perMinute) => perMinute.HasValue ? Rate(perMinute.Value) : null;

    /// <summary>A rate typed in the selected unit, as per-minute.</summary>
    public static double ToPerMinute(double rate) => Hours ? rate / 60.0 : rate;

    /// <summary>Hours need two more decimals to keep the same precision.</summary>
    public static int Decimals(int minuteDecimals) => Hours ? minuteDecimals + 2 : minuteDecimals;

    /// <summary>Converts a metric by its key: times, rates, or (unchanged) counts and ratios.</summary>
    public static double Metric(string key, double value)
    {
        if (key.EndsWith("_time", StringComparison.Ordinal))
        {
            return Time(value);
        }

        return key == "throughput" || key.Contains("_rate") ? Rate(value) : value;
    }

    public static string MetricLabel(string key)
    {
        string unit = key.EndsWith("_time", StringComparison.Ordinal) ? Short
            : key == "throughput" ? PerShort : string.Empty;
        return Fmt.Label(key) + (unit.Length == 0 ? string.Empty : " (" + unit + ")");
    }

    /// <summary>Rewrites a typed rate after a unit change. Non-numbers are left alone.</summary>
    public static string ConvertRateText(string text, bool toHours)
    {
        double value;
        if (!PyFloat.TryParse(text, out value) || !double.IsFinite(value))
        {
            return text;
        }

        return (toHours ? value * 60.0 : value / 60.0).ToString("G10", CultureInfo.InvariantCulture);
    }

    /// <summary>Keeps a rate box meaning the same thing when the unit changes. Defaults are per minute.</summary>
    public static void BindRate(TextBox box)
    {
        if (Hours)
        {
            box.Text = ConvertRateText(box.Text ?? string.Empty, true);
        }

        Changed += () => box.Text = ConvertRateText(box.Text ?? string.Empty, Hours);
    }

    /// <summary>Keeps a label's unit text current.</summary>
    public static void BindText(TextBlock block, Func<string> text)
    {
        block.Text = text();
        Changed += () => block.Text = text();
    }
}
