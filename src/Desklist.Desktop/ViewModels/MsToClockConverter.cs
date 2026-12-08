using System.Globalization;
using System.Windows.Data;
using Desklist.Core.Export;

namespace Desklist.Desktop.ViewModels;

/// <summary>Shows a millisecond offset as mm:ss (or h:mm:ss) in the transcript grid.</summary>
public sealed class MsToClockConverter : IValueConverter
{
    public static readonly MsToClockConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is long ms ? SessionExporter.Clock(ms) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
