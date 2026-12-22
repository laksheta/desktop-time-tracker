using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Probe : Form
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new Probe { Text = System.IO.Path.GetFileNameWithoutExtension(Application.ExecutablePath) });
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x8002)
            NotifyWinEvent(3, Handle, 0, 0);
        base.WndProc(ref message);
    }

    [DllImport("user32.dll")]
    private static extern void NotifyWinEvent(uint eventType, IntPtr window, int objectId, int childId);
}
