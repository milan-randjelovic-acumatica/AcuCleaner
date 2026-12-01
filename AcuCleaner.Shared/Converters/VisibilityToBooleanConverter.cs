using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Two-way converter between <see cref="Visibility"/> and <see cref="bool"/>; <see cref="Visibility.Visible"/> is <c>true</c>.
    /// </summary>
    public class VisibilityToBooleanConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is true ? Visibility.Visible : Visibility.Collapsed;
    }
}
