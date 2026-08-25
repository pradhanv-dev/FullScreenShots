using System.IO;
using System.Reflection;

namespace FullScreenShots
{
    // Accessor for the camera-shutter WAV embedded into the exe at build time
    // (see installer: csc /res:shutter.wav,FullScreenShots.shutter.wav).
    internal static class Shutter
    {
        public static Stream Open()
        {
            try
            {
                return Assembly.GetExecutingAssembly()
                               .GetManifestResourceStream("FullScreenShots.shutter.wav");
            }
            catch { return null; }
        }
    }
}
