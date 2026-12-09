using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SmartDeID;

/// <summary>أدوات بسيطة للصور: فتح صورة، ورسم مربعات الاكتشاف عليها.</summary>
public static class ImageHelper
{
    /// <summary>
    /// يفتح الصورة بدون قفل الملف، ويصحح دوران صور الهاتف (EXIF).
    /// </summary>
    public static Bitmap Load(string path)
    {
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        using var img = Image.FromStream(stream);

        const int orientationTag = 0x0112;
        if (img.PropertyIdList.Contains(orientationTag))
        {
            var rotate = img.GetPropertyItem(orientationTag).Value[0] switch
            {
                3 => RotateFlipType.Rotate180FlipNone,
                6 => RotateFlipType.Rotate90FlipNone,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };
            img.RotateFlip(rotate);
        }

        var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.DrawImage(img, 0, 0, img.Width, img.Height);
        return bmp;
    }

    /// <summary>لون كل نوع: الأحمر للمعلومات الحساسة، والأخضر لباقي الأجسام.</summary>
    public static Color ColorOf(string label) => label switch
    {
        Labels.Face => Color.FromArgb(236, 70, 71),
        Labels.Plate => Color.FromArgb(244, 114, 48),
        Labels.Number => Color.FromArgb(106, 76, 226),
        _ => Color.FromArgb(0, 138, 23)
    };

    /// <summary>
    /// يرسم كل ما اكتشفه الذكاء الاصطناعي: الأجسام العامة بخط رفيع،
    /// والمعلومات الحساسة (التي سنخفيها) بخط سميك.
    /// </summary>
    public static Bitmap DrawDetections(Bitmap source, IEnumerable<Detection> objects, IEnumerable<Detection> sensitive)
    {
        var result = new Bitmap(source);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float unit = Math.Max(source.Width, source.Height) / 400f;   // سماكة الخط تتناسب مع حجم الصورة
        using var font = new Font("Segoe UI", Math.Max(9f, unit * 4.5f), FontStyle.Bold, GraphicsUnit.Pixel);

        void Draw(Detection d, float width)
        {
            var color = ColorOf(d.Label);
            using var pen = new Pen(color, width);
            g.DrawRectangle(pen, d.Box.X, d.Box.Y, d.Box.Width, d.Box.Height);

            string text = $"{d.Label} {d.Confidence:0.00}";
            var size = g.MeasureString(text, font);
            float y = d.Box.Y - size.Height < 0 ? d.Box.Y : d.Box.Y - size.Height;
            using var back = new SolidBrush(color);
            g.FillRectangle(back, d.Box.X, y, size.Width, size.Height);
            g.DrawString(text, font, Brushes.White, d.Box.X, y);
        }

        foreach (var d in objects) Draw(d, Math.Max(1.5f, unit * 0.8f));
        foreach (var d in sensitive) Draw(d, Math.Max(2.5f, unit * 1.6f));
        return result;
    }
}
