using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Computes the state of a package row's download button from (canDownload, rowBuildId, downloadingBuildId).
    /// The row being downloaded stays enabled so that the download can be cancelled.
    /// Use the converter parameter "ToolTip" to get the tooltip instead of the enabled state.
    /// </summary>
    public class DownloadButtonStateConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            bool canDownload = values.Length > 0 && values[0] is bool b && b;
            bool isDownloading = values.Length > 2 && values[1] is int rowId && values[2] is int downloadingId && rowId == downloadingId;

            if (parameter is string p && p == "ToolTip")
                return isDownloading ? "Cancel the download" : "Download this package";

            return canDownload || isDownloading;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
