using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SliceIt
{
    static class DateIcon
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int wEventId, int uFlags, string dwItem1, IntPtr dwItem2);

        private static readonly object _cacheLock = new object();
        private static readonly Dictionary<string, byte[]> _icoCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        private static readonly string[] MonthsRu = new string[]
        {
            "", "ЯНВ", "ФЕВ", "МАР", "АПР", "МАЙ", "ИЮН",
            "ИЮЛ", "АВГ", "СЕН", "ОКТ", "НОЯ", "ДЕК"
        };

        private static readonly string[] MonthsEn = new string[]
        {
            "", "JAN", "FEB", "MAR", "APR", "MAY", "JUN",
            "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"
        };

        private static Color[] GetSeasonColors(int month)
        {
            // Returns [headerTop, headerBottom, accentGlow]
            switch (month)
            {
                case 1:
                case 2:
                    return new Color[] { Color.FromArgb(255, 10, 132, 255), Color.FromArgb(255, 48, 176, 255), Color.FromArgb(255, 90, 200, 250) };
                case 3:
                case 4:
                case 5:
                    return new Color[] { Color.FromArgb(255, 48, 209, 88), Color.FromArgb(255, 18, 168, 120), Color.FromArgb(255, 99, 230, 160) };
                case 6:
                case 7:
                case 8:
                    return new Color[] { Color.FromArgb(255, 255, 159, 10), Color.FromArgb(255, 255, 82, 82), Color.FromArgb(255, 255, 190, 60) };
                case 9:
                case 10:
                case 11:
                    return new Color[] { Color.FromArgb(255, 191, 90, 242), Color.FromArgb(255, 120, 65, 230), Color.FromArgb(255, 215, 140, 255) };
                default:
                    return new Color[] { Color.FromArgb(255, 94, 92, 230), Color.FromArgb(255, 40, 140, 255), Color.FromArgb(255, 100, 210, 255) };
            }
        }

        private static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Bitmap RenderIconBitmap(DateTime date, int size, bool english)
        {
            // Always draw at 256x256 for crisp vector quality, then downscale if smaller
            Bitmap hi = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(hi))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                Color[] pal = GetSeasonColors(date.Month);
                RectangleF card = new RectangleF(14, 18, 228, 224);
                float radius = 48f;

                // Soft drop shadow
                using (GraphicsPath sh = RoundedRect(new RectangleF(18, 26, 220, 220), radius))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(65, 0, 0, 0)))
                {
                    g.FillPath(sb, sh);
                }

                // Back folder tab peeking out slightly at top-left for "folder" feel
                using (GraphicsPath tab = RoundedRect(new RectangleF(24, 6, 98, 42), 16f))
                using (LinearGradientBrush tb = new LinearGradientBrush(new PointF(0, 6), new PointF(0, 48), pal[0], pal[1]))
                {
                    g.FillPath(tb, tab);
                }

                // Main rounded dark-glass card body
                using (GraphicsPath body = RoundedRect(card, radius))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(0, card.Top), new PointF(0, card.Bottom),
                        Color.FromArgb(255, 42, 46, 62), Color.FromArgb(255, 20, 22, 32)))
                    {
                        g.FillPath(bg, body);
                    }

                    // Clipped seasonal gradient header band (month)
                    g.SetClip(body);
                    RectangleF hdr = new RectangleF(card.X, card.Y, card.Width, 68);
                    using (LinearGradientBrush hb = new LinearGradientBrush(
                        new PointF(hdr.Left, hdr.Top), new PointF(hdr.Right, hdr.Bottom), pal[0], pal[1]))
                    {
                        g.FillRectangle(hb, hdr);
                    }

                    // Glossy highlight strip on header
                    using (LinearGradientBrush gloss = new LinearGradientBrush(
                        new PointF(0, hdr.Top), new PointF(0, hdr.Top + 34),
                        Color.FromArgb(65, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    {
                        g.FillRectangle(gloss, hdr.X, hdr.Y, hdr.Width, 34);
                    }

                    // Subtle bottom divider under header
                    using (Pen div = new Pen(Color.FromArgb(40, 255, 255, 255), 1.5f))
                    {
                        g.DrawLine(div, card.X, hdr.Bottom, card.Right, hdr.Bottom);
                    }

                    // Small translucent bottom accent glow
                    using (LinearGradientBrush glow = new LinearGradientBrush(
                        new PointF(0, card.Bottom - 54), new PointF(0, card.Bottom),
                        Color.FromArgb(0, pal[2]), Color.FromArgb(38, pal[2])))
                    {
                        g.FillRectangle(glow, card.X, card.Bottom - 54, card.Width, 54);
                    }
                    g.ResetClip();

                    // Outer glass rim highlight
                    using (Pen rim = new Pen(Color.FromArgb(90, 255, 255, 255), 2.5f))
                    {
                        g.DrawPath(rim, body);
                    }
                }

                // Month text inside header band
                string[] months = english ? MonthsEn : MonthsRu;
                string monthStr = months[Math.Max(1, Math.Min(12, date.Month))];
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;

                    using (Font fMonth = new Font("Segoe UI", 28f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush bShadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    using (SolidBrush bWhite = new SolidBrush(Color.White))
                    {
                        RectangleF mRect = new RectangleF(card.X, card.Y + 2, card.Width, 64);
                        g.DrawString(monthStr, fMonth, bShadow, new RectangleF(mRect.X, mRect.Y + 2, mRect.Width, mRect.Height), sf);
                        g.DrawString(monthStr, fMonth, bWhite, mRect, sf);
                    }

                    // Big crisp day number
                    string dayStr = date.Day.ToString("00");
                    using (Font fDay = new Font("Segoe UI", 104f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(255, 250, 252, 255)))
                    {
                        RectangleF dRect = new RectangleF(card.X, card.Y + 62, card.Width, 122);
                        g.DrawString(dayStr, fDay, bWhite, dRect, sf);
                    }

                    // Year + tiny dot badge at bottom
                    string yearStr = date.Year.ToString();
                    using (Font fYear = new Font("Segoe UI", 21f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush bYear = new SolidBrush(Color.FromArgb(190, 220, 232, 250)))
                    {
                        RectangleF yRect = new RectangleF(card.X, card.Y + 178, card.Width, 34);
                        g.DrawString(yearStr, fYear, bYear, yRect, sf);
                    }
                }

                // Small colored dot indicator on left & right of year for balanced visual polish
                using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(180, pal[2])))
                {
                    g.FillEllipse(dotBrush, card.X + 66, card.Y + 192, 7, 7);
                    g.FillEllipse(dotBrush, card.Right - 73, card.Y + 192, 7, 7);
                }
            }

            if (size == 256) return hi;

            Bitmap scaled = null;
            try
            {
                scaled = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics gs = Graphics.FromImage(scaled))
                {
                    gs.SmoothingMode = SmoothingMode.AntiAlias;
                    gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gs.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gs.DrawImage(hi, 0, 0, size, size);
                }
                return scaled;
            }
            catch
            {
                if (scaled != null) scaled.Dispose();
                throw;
            }
            finally
            {
                hi.Dispose();
            }
        }

        private static byte[] BuildIcoBytes(DateTime date, bool english)
        {
            string key = (english ? "en_" : "ru_") + date.ToString("yyyy-MM-dd");
            lock (_cacheLock)
            {
                byte[] cached;
                if (_icoCache.TryGetValue(key, out cached)) return cached;
            }
            int[] sizes = new int[] { 256, 64, 32, 16 };
            byte[][] pngs = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderIconBitmap(date, sizes[i], english))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngs[i] = ms.ToArray();
                }
            }

            byte[] result;
            using (MemoryStream outMs = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(outMs))
            {
                bw.Write((ushort)0);               // reserved
                bw.Write((ushort)1);               // type: icon
                bw.Write((ushort)sizes.Length);    // count

                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int sz = sizes[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0);             // colors
                    bw.Write((byte)0);             // reserved
                    bw.Write((ushort)1);           // planes
                    bw.Write((ushort)32);          // bpp
                    bw.Write((uint)pngs[i].Length);
                    bw.Write((uint)offset);
                    offset += pngs[i].Length;
                }
                for (int i = 0; i < sizes.Length; i++)
                {
                    bw.Write(pngs[i]);
                }
                result = outMs.ToArray();
            }
            lock (_cacheLock)
            {
                if (_icoCache.Count < 128) _icoCache[key] = result;
            }
            return result;
        }

        public static void ApplyToFolder(string folderPath, DateTime date, bool english)
        {
            try
            {
                Directory.CreateDirectory(folderPath);
                string icoPath = Path.Combine(folderPath, "folder.ico");
                string iniPath = Path.Combine(folderPath, "desktop.ini");

                if (File.Exists(icoPath) && File.Exists(iniPath))
                    return;

                if (File.Exists(icoPath))
                    File.SetAttributes(icoPath, FileAttributes.Normal);
                if (File.Exists(iniPath))
                    File.SetAttributes(iniPath, FileAttributes.Normal);

                byte[] icoData = BuildIcoBytes(date, english);
                File.WriteAllBytes(icoPath, icoData);

                string ini = "[.ShellClassInfo]\r\nIconResource=folder.ico,0\r\nIconFile=folder.ico\r\nIconIndex=0\r\n";
                File.WriteAllText(iniPath, ini, Encoding.Unicode);

                File.SetAttributes(icoPath, FileAttributes.Hidden | FileAttributes.System);
                File.SetAttributes(iniPath, FileAttributes.Hidden | FileAttributes.System);

                DirectoryInfo di = new DirectoryInfo(folderPath);
                di.Attributes = di.Attributes | FileAttributes.ReadOnly;

                // Notify Windows Explorer to immediately refresh the folder icon
                SHChangeNotify(0x00002000 | 0x00001000, 0x0005, folderPath, IntPtr.Zero);
            }
            catch { }
        }

        public static bool HasOnlyMetaFiles(string folderPath)
        {
            try
            {
                if (!Directory.Exists(folderPath)) return false;
                string[] files = Directory.GetFiles(folderPath);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (!string.Equals(name, "folder.ico", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                return Directory.GetDirectories(folderPath).Length == 0;
            }
            catch { return false; }
        }

        public static void DeleteEmptyMetaFolder(string folderPath)
        {
            try
            {
                if (!HasOnlyMetaFiles(folderPath)) return;
                string icoPath = Path.Combine(folderPath, "folder.ico");
                string iniPath = Path.Combine(folderPath, "desktop.ini");
                if (File.Exists(icoPath)) { File.SetAttributes(icoPath, FileAttributes.Normal); File.Delete(icoPath); }
                if (File.Exists(iniPath)) { File.SetAttributes(iniPath, FileAttributes.Normal); File.Delete(iniPath); }
                DirectoryInfo di = new DirectoryInfo(folderPath);
                di.Attributes = di.Attributes & ~FileAttributes.ReadOnly;
                Directory.Delete(folderPath, false);
            }
            catch { }
        }
    }
}
