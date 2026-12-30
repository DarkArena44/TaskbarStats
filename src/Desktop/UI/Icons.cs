using System.Diagnostics;
using Avalonia.Media.Imaging;

namespace TaskbarStats.UI;

public static partial class Icons
{
    static ImageSource? Load(string path)
    {
        try
        {
            using var png = OperatingSystem.IsMacOS() ? Mac.AppIcon.Read(path) : Linux.AppIcon.Read(path);
            return png is null ? null : Bitmap.DecodeToWidth(png, 40);
        }
        catch (Exception e)
        {
            Trace.WriteLine($"Icon of {path}: {e.Message}");
            return null;
        }
    }
}
