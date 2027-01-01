using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System.UserProfile;

static class LockScreenBridge
{
    // Windows may re-encode the PNG. Compare every pixel, independent of
    // compression and metadata. The original URI alone can point at a stale image.
    internal static bool SameImage(Stream source,Stream current)
    {
        using(var a=new Bitmap(source))
        using(var b=new Bitmap(current)) {
            if(a.Size!=b.Size)return false;
            var rect=new Rectangle(Point.Empty,a.Size);
            var left=new int[a.Width];
            var right=new int[a.Width];
            var x=a.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                var y=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try {
                    for(int row=0;row<rect.Height;row++){
                        Marshal.Copy(IntPtr.Add(x.Scan0,row*x.Stride),left,0,left.Length);
                        Marshal.Copy(IntPtr.Add(y.Scan0,row*y.Stride),right,0,right.Length);
                        for(int col=0;col<rect.Width;col++)if(left[col]!=right[col])return false;
                    }
                    return true;
                } finally { b.UnlockBits(y); }
            } finally { a.UnlockBits(x); }
        }
    }

    [STAThread] static int Main(string[] args)
    {
        try {
            if(args.Length!=2 || (args[0]!="--apply" && args[0]!="--read-check")) throw new ArgumentException("Unknown lock-screen action.");
            string image=Path.GetFullPath(args[1]);
            var opening=StorageFile.GetFileFromPathAsync(image).AsTask();
            if(!opening.Wait(30000)) throw new TimeoutException("Opening the lock-screen image timed out.");
            var file=opening.GetAwaiter().GetResult();
            if(args[0]=="--apply") {
                var setting=LockScreen.SetImageFileAsync(file).AsTask();
                if(!setting.Wait(30000)) throw new TimeoutException("Windows has not finished setting the lock screen.");
                setting.GetAwaiter().GetResult();
            }
            using(var source=File.OpenRead(image))
            using(var stream=LockScreen.GetImageStream().AsStreamForRead())
                if(!SameImage(source,stream) && args[0]=="--apply")
                    throw new IOException("Windows did not read back the selected lock-screen image.");
            // Read-check exercises storage/stream interop without changing the user's image.
            return 0;
        } catch(Exception error) {
            string state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TechLoungeOS");
            try{Directory.CreateDirectory(state);File.WriteAllText(Path.Combine(state,"lock-screen-error.txt"),error.ToString());}catch(IOException){}catch(UnauthorizedAccessException){}
            return 1;
        }
    }
}
