using Microsoft.TeamFoundation.Build.WebApi;
using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Converts a <see cref="Build"/> to its display status: the result for a completed build, otherwise the current status.
    /// </summary>
    public class BuildStatusConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is Build build))
                return string.Empty;

            if (build.Status == BuildStatus.Completed && build.Result.HasValue)
                return SplitWords(build.Result.Value.ToString());

            return build.Status.HasValue ? SplitWords(build.Status.Value.ToString()) : string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static string SplitWords(string text)
            => System.Text.RegularExpressions.Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " ");
    }
}
