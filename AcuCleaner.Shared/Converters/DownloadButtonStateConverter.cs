using Microsoft.TeamFoundation.Build.WebApi;
using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuCleaner.Shared.Converters
{
    /// <summary>
    /// Computes the state of a package row's download button from (canDownload, rowBuildId, downloadingBuildId, buildStatus).
    /// The row being downloaded stays enabled so that the download can be cancelled; builds that are not completed cannot be downloaded.
    /// Use the converter parameter "ToolTip" to get the tooltip instead of the enabled state.
    /// </summary>
    public class DownloadButtonStateConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            bool canDownload = values.Length > 0 && values[0] is bool b && b;
            bool isDownloading = values.Length > 2 && values[1] is int rowId && values[2] is int downloadingId && rowId == downloadingId;
            bool isCompleted = values.Length > 3 && values[3] is BuildStatus status && status == BuildStatus.Completed;

            if (parameter is string p && p == "ToolTip")
            {
                if (isDownloading)
                    return "Cancel the download";

                return isCompleted ? "Download this package" : "The build is not completed yet";
            }

            return isDownloading || (canDownload && isCompleted);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
