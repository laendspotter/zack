// wlan und bluetooth direkt schalten
using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Radios;
using Windows.Foundation;

public static class Funk
{
    static Task<T> Wait<T>(IAsyncOperation<T> op)
    {
        var done = new TaskCompletionSource<T>();
        op.Completed = (o, status) =>
        {
            if (status == AsyncStatus.Completed) done.TrySetResult(o.GetResults());
            else done.TrySetException(new InvalidOperationException("radio: " + status));
        };
        return done.Task;
    }

    static async Task<Radio> Find(bool bluetooth)
    {
        var all = await Wait(Radio.GetRadiosAsync());
        var kind = bluetooth ? RadioKind.Bluetooth : RadioKind.WiFi;
        return all.FirstOrDefault(r => r.Kind == kind);
    }

    // null = gibt's nicht oder windows lässt nicht ran
    public static async Task<bool?> On(bool bluetooth)
    {
        try
        {
            var r = await Find(bluetooth);
            return r == null ? (bool?)null : r.State == RadioState.On;
        }
        catch { return null; }
    }

    public static async Task<bool> Flip(bool bluetooth)
    {
        try
        {
            var r = await Find(bluetooth);
            if (r == null || await Wait(Radio.RequestAccessAsync()) != RadioAccessStatus.Allowed) return false;
            return await Wait(r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On)) == RadioAccessStatus.Allowed;
        }
        catch { return false; }
    }
}
