// hänger-wächter: antwortet der ui-thread nicht, landet in haenger.txt, wo er grad steckt
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Threading;

public static class Stall
{
    static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "haenger.txt");

    // vom ui-thread aus aufrufen
    public static void Watch()
    {
        var ui = Thread.CurrentThread;
        var dispatcher = Dispatcher.CurrentDispatcher;
        new Thread(delegate()
        {
            var answered = new AutoResetEvent(false);
            while (true)
            {
                Thread.Sleep(250);
                var clock = Stopwatch.StartNew();
                // input: so merkt man auch, wenn klicks nicht mehr drankommen
                dispatcher.BeginInvoke(DispatcherPriority.Input, (Action)(() => answered.Set()));
                if (answered.WaitOne(500)) continue;
                var where = Where(ui);
                Log("hängt, ui-thread steht hier:\r\n" + where);
                if (!answered.WaitOne(5000))
                {
                    Log("hängt seit 5 s, jetzt hier:\r\n" + Where(ui));
                    answered.WaitOne();
                }
                Log("wieder da nach " + clock.ElapsedMilliseconds + " ms");
            }
        }) { IsBackground = true, Name = "hänger-wächter", Priority = ThreadPriority.AboveNormal }.Start();
    }

#pragma warning disable 618
    static string Where(Thread ui)
    {
        try
        {
            // falls das lesen selber klemmt (der angehaltene thread hält eine sperre): nach 1 s weiterlaufen lassen
            using (new Timer(delegate { try { ui.Resume(); } catch { } }, null, 1000, Timeout.Infinite))
            {
                ui.Suspend();
                try { return new StackTrace(ui, false).ToString(); }
                finally { try { ui.Resume(); } catch { } }
            }
        }
        catch (Exception ex) { return "stack nicht lesbar: " + ex.Message; }
    }
#pragma warning restore 618

    static void Log(string text)
    {
        try
        {
            if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
            File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + text + Environment.NewLine);
        }
        catch { }
    }
}
