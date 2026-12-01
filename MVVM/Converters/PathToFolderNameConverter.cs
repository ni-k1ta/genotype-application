using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace GenotypeApplication.MVVM.Converters
{
    /// <summary>Shows only the last folder of a path (the full path is shown in the tooltip), e.g. in narrow fields.</summary>
    public class PathToFolderNameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var path = value?.ToString();
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;

            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            return string.IsNullOrEmpty(name) ? path : name; // a drive root ("D:\") has no folder name
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
