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
            bool buildCompleted = values.Length > 3 && values[3] is BuildStatus status && status == BuildStatus.Completed;
            bool buildSucceeded = values.Length > 4 && values[4] is BuildResult result && (result == BuildResult.Succeeded || result == BuildResult.PartiallySucceeded);
            if (parameter is string p && p == "ToolTip")
            {
                if (isDownloading)
                    return "Cancel the download";

                return buildCompleted ? "Download this package" : "The build is not completed yet";
            }

            return isDownloading || (canDownload && buildCompleted && buildSucceeded);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
