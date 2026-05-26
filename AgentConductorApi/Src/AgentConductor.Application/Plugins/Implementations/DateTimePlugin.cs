using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;

namespace AgentConductor.Application.Plugins.Implementations;

[Plugin("DateTime")]
[Description("Provides current date, time, and timezone information.")]
public class DateTimePlugin(ILogger<DateTimePlugin> _logger)
{
    [KernelFunction("GetCurrentDateTime")]
    [Description("Returns the current date and time in UTC.")]
    public string GetCurrentDateTime()
    {
        string result = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        _logger.LogInformation("[DateTime] GetCurrentDateTime invoked, returning: {Result}.", result);
        return result;
    }

    [KernelFunction("GetCurrentDate")]
    [Description("Returns the current date in UTC.")]
    public string GetCurrentDate()
    {
        string result = DateTime.UtcNow.ToString("yyyy-MM-dd");
        _logger.LogInformation("[DateTime] GetCurrentDate invoked, returning: {Result}.", result);
        return result;
    }

    [KernelFunction("GetDayOfWeek")]
    [Description("Returns the current day of the week.")]
    public string GetDayOfWeek()
    {
        string result = DateTime.UtcNow.DayOfWeek.ToString();
        _logger.LogInformation("[DateTime] GetDayOfWeek invoked, returning: {Result}.", result);
        return result;
    }

    [KernelFunction("ConvertTimezone")]
    [Description("Converts a UTC time to the specified timezone.")]
    public string ConvertTimezone(
        [Description("The UTC time in format 'yyyy-MM-dd HH:mm'")] string utcTime,
        [Description("The target timezone ID, e.g. 'America/New_York', 'Europe/London'")] string timezoneId)
    {
        try
        {
            var dt = System.DateTime.Parse(utcTime, null, System.Globalization.DateTimeStyles.AssumeUniversal);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
            var converted = TimeZoneInfo.ConvertTimeFromUtc(dt.ToUniversalTime(), tz);
            return converted.ToString("yyyy-MM-dd HH:mm:ss") + $" ({timezoneId})";
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }
}
