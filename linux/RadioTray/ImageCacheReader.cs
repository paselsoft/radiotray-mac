using System;
using System.IO;
using Avalonia.Media.Imaging;

namespace RadioTray
{
    internal static partial class ImageCache
    {
        /// <summary>Lato più corto dell'immagine in pixel; 0 se non si legge.</summary>
        private static int Side(byte[] data)
        {
            using (var b = ToImage(data)) return b == null ? 0 : Math.Min(b.PixelSize.Width, b.PixelSize.Height);
        }

        public static Bitmap ToImage(byte[] data)
        {
            if (data == null) return null;
            try { using (var ms = new MemoryStream(data)) return new Bitmap(ms); }
            catch (Exception) { return null; }   // formato non riconosciuto
        }
    }
}
