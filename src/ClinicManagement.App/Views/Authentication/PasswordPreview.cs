using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClinicManagement.App.Views.Authentication;

// Reveal only while the user is inspecting the value. The PasswordBox remains its sole editor.
public sealed class PasswordPreview : FrameworkElement
{
    public PasswordBox? Source { get; set; }

    protected override void OnRender(DrawingContext context)
    {
        if (Source is not { } input || !IsVisible)
        {
            return;
        }

        context.DrawRectangle(input.Background, null, new Rect(RenderSize));
        using var password = input.SecurePassword;
        var buffer = Marshal.SecureStringToBSTR(password);
        try
        {
            var typeface = new Typeface(input.FontFamily, input.FontStyle, input.FontWeight, input.FontStretch);
            double x = 0;
            for (var i = 0; i < password.Length && x < ActualWidth; i++)
            {
                var first = (char)Marshal.ReadInt16(buffer, i * sizeof(char));
                var scalar = first.ToString();
                if (char.IsHighSurrogate(first) && i + 1 < password.Length)
                {
                    var second = (char)Marshal.ReadInt16(buffer, (i + 1) * sizeof(char));
                    if (char.IsLowSurrogate(second))
                    {
                        scalar = char.ConvertFromUtf32(char.ConvertToUtf32(first, second));
                        i++;
                    }
                }

                var glyph = new FormattedText(scalar, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    typeface, input.FontSize, input.Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                context.DrawText(glyph, new Point(x, (ActualHeight - glyph.Height) / 2));
                x += glyph.WidthIncludingTrailingWhitespace;
            }
        }
        finally
        {
            Marshal.ZeroFreeBSTR(buffer);
        }
    }
}
