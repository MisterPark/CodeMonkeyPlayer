using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace CodeMonkeyPlayer
{
    internal static class ShellThumbnail
    {
        [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int X, Y; }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageFactory { [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IImageFactory factory);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
        public static Image Load(string path)
        {
            IImageFactory factory = null; IntPtr bitmap = IntPtr.Zero;
            try
            {
                Guid id = typeof(IImageFactory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out factory) != 0) return null;
                // Thumbnail-only: use a neutral placeholder when Windows cannot decode the video.
                if (factory.GetImage(new NativeSize { X = 160, Y = 90 }, 8, out bitmap) != 0) return null;
                using (var source = Image.FromHbitmap(bitmap)) return new Bitmap(source);
            }
            catch (COMException) { return null; }
            finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (factory != null) Marshal.ReleaseComObject(factory); }
        }
    }
}
