// windows-taste alleine = launchpad. kombis (win+e, win+l ...) bleiben wie sie sind.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public class WinKey
{
    delegate IntPtr Hook(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct KEY { public int vk, scan, flags, time; public IntPtr extra; }
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Hook proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

    readonly Hook proc;          // muss referenziert bleiben, sonst räumt .net ihn weg
    readonly Func<bool> wanted;
    readonly Action pressed;
    IntPtr hook;
    bool alone;

    public WinKey(Func<bool> wanted, Action pressed)
    {
        this.wanted = wanted;
        this.pressed = pressed;
        proc = OnKey;
        // eigener thread mit eigener nachrichtenschleife: hängt die oberfläche mal kurz,
        // wirft windows den haken sonst ohne meldung raus und die taste macht wieder das startmenü
        var t = new Thread(delegate()
        {
            hook = SetWindowsHookEx(13, proc, GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName), 0);
            System.Windows.Forms.Application.Run();
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Priority = ThreadPriority.AboveNormal;
        t.IsBackground = true;
        t.Start();
    }

    public void Stop()
    {
        if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            var key = (KEY)Marshal.PtrToStructure(l, typeof(KEY));
            bool injected = (key.flags & 0x10) != 0;
            bool win = key.vk == 0x5B || key.vk == 0x5C;
            int msg = (int)w;
            bool down = msg == 0x100 || msg == 0x104;
            if (!injected)
            {
                if (win && down) alone = true;
                else if (down) alone = false;     // kombi, finger weg
                else if (win && alone)
                {
                    alone = false;
                    if (wanted())
                    {
                        // eine leere taste dazwischen, dann macht windows das startmenü nicht auf
                        keybd_event(0xE8, 0, 0, IntPtr.Zero);
                        keybd_event(0xE8, 0, 2, IntPtr.Zero);
                        pressed();
                    }
                }
            }
        }
        return CallNextHookEx(hook, code, w, l);
    }
}
