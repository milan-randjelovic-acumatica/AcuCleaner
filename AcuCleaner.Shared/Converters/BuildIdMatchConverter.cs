using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Returns <c>true</c> when both bound values are the same build id (used to find the row that is being downloaded).
    /// </summary>
    public class BuildIdMatchConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length == 2 && values[0] is int rowId && values[1] is int downloadingId && rowId == downloadingId;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
