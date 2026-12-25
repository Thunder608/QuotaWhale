using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeepSeekBadge
{
    public static class AlphaLayer
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int CX; public int CY; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr h);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        private const int ULW_ALPHA = 0x02;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint DIB_RGB_COLORS = 0;
        private const uint BI_RGB = 0;

        public static bool Present(IntPtr hwnd, Bitmap premultipliedPArgb, int x, int y)
        {
            if (hwnd == IntPtr.Zero || premultipliedPArgb == null) return false;
            if (premultipliedPArgb.PixelFormat != PixelFormat.Format32bppPArgb) return false;

            int width = premultipliedPArgb.Width;
            int height = premultipliedPArgb.Height;
            if (width <= 0 || height <= 0) return false;

            IntPtr hdcScreen = IntPtr.Zero;
            IntPtr hdcMem = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr hOld = IntPtr.Zero;
            BitmapData data = null;
            bool locked = false;

            try
            {
                hdcScreen = CreateCompatibleDC(IntPtr.Zero);
                if (hdcScreen == IntPtr.Zero) return false;

                hdcMem = CreateCompatibleDC(hdcScreen);
                if (hdcMem == IntPtr.Zero) return false;

                BITMAPINFO bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = BI_RGB;

                IntPtr bits;
                hBitmap = CreateDIBSection(hdcScreen, ref bmi, DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero) return false;

                hOld = SelectObject(hdcMem, hBitmap);
                if (hOld == IntPtr.Zero || hOld == (IntPtr)(-1)) return false;

                data = premultipliedPArgb.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                locked = true;

                int srcStride = data.Stride;
                int dstStride = width * 4;
                IntPtr srcBase = data.Scan0;

                for (int row = 0; row < height; row++)
                {
                    IntPtr srcRow = IntPtr.Add(srcBase, row * srcStride);
                    IntPtr dstRow = IntPtr.Add(bits, row * dstStride);
                    byte[] buffer = new byte[dstStride]; Marshal.Copy(srcRow,buffer,0,dstStride); Marshal.Copy(buffer,0,dstRow,dstStride);
                }

                POINT pptDst = new POINT { X = x, Y = y };
                SIZE size = new SIZE { CX = width, CY = height };
                POINT pptSrc = new POINT { X = 0, Y = 0 };
                BLENDFUNCTION blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };

                return UpdateLayeredWindow(hwnd, IntPtr.Zero, ref pptDst, ref size, hdcMem, ref pptSrc, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (locked && data != null)
                {
                    try { premultipliedPArgb.UnlockBits(data); } catch { }
                }
                if (hdcMem != IntPtr.Zero && hOld != IntPtr.Zero && hOld != (IntPtr)(-1))
                {
                    try { SelectObject(hdcMem, hOld); } catch { }
                }
                if (hBitmap != IntPtr.Zero) { try { DeleteObject(hBitmap); } catch { } }
                if (hdcMem != IntPtr.Zero) { try { DeleteDC(hdcMem); } catch { } }
                if (hdcScreen != IntPtr.Zero) { try { DeleteDC(hdcScreen); } catch { } }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern void CopyMemory(IntPtr dest, IntPtr src, uint count);
    }
}