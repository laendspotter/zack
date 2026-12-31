// text aus einem bild lesen, mit der texterkennung die windows schon mitbringt (läuft komplett auf dem pc)
using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

public static class Texterkennung
{
    // windows-aufgaben ohne astask(), das bräuchte das sdk
    static Task<T> Wait<T>(IAsyncOperation<T> op)
    {
        var done = new TaskCompletionSource<T>();
        op.Completed = (o, status) =>
        {
            if (status == AsyncStatus.Completed) done.TrySetResult(o.GetResults());
            else done.TrySetException(new InvalidOperationException("ocr: " + status));
        };
        return done.Task;
    }

    // leer = nix gefunden oder keine texterkennung installiert
    public static async Task<string> Read(string path)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) return "";
        var file = await Wait(StorageFile.GetFileFromPathAsync(path));
        using (var stream = await Wait(file.OpenAsync(FileAccessMode.Read)))
        {
            var decoder = await Wait(BitmapDecoder.CreateAsync(stream));
            using (var bitmap = await Wait(decoder.GetSoftwareBitmapAsync()))
            {
                var result = await Wait(engine.RecognizeAsync(bitmap));
                return string.Join("\r\n", result.Lines.Select(l => l.Text).ToArray());
            }
        }
    }
}
