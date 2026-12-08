using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Strips the <c>refs/heads/</c> prefix from a source branch name.
    /// </summary>
    public class BranchNameConverter : IValueConverter
    {
        private const string BranchPrefix = "refs/heads/";

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var branch = value as string;
            if (string.IsNullOrEmpty(branch))
                return string.Empty;

            return branch.StartsWith(BranchPrefix, StringComparison.OrdinalIgnoreCase) ? branch.Substring(BranchPrefix.Length) : branch;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
