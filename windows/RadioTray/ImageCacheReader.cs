using System;
using System.Drawing;
using System.IO;

namespace RadioTray
{
    internal static partial class ImageCache
    {
        /// <summary>Lato più corto dell'immagine in pixel; 0 se non si legge.</summary>
        private static int Side(byte[] data)
        {
            if (data == null) return 0;
            try
            {
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms))
                    return Math.Min(img.Width, img.Height);
            }
            catch (Exception) { return 0; }
        }

        /// <summary>Immagine da byte (copiata, così lo stream si può chiudere).</summary>
        public static Image ToImage(byte[] data)
        {
            if (data == null) return null;
            try
            {
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms))
                    return new Bitmap(img);
            }
            catch (Exception) { return null; }
        }
    }
}
