using AcuTools.Services.Azure;
using Microsoft.TeamFoundation.Build.WebApi;
using System;
using System.Globalization;
using System.Windows.Data;

namespace AcuTools.Shared.Converters
{
    /// <summary>
    /// Returns <c>true</c> when the package of a build is already in the output folder.
    /// The bound values are (build, output path, refresh counter); the last two only cause the binding to be re-evaluated.
    /// </summary>
    public class PackageDownloadedConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length > 1 && values[0] is Build build && values[1] is string outputPath
                && AzureDevOpsManager.GetDownloadedPackagePath(outputPath, build) != null;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
