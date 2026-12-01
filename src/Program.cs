using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RalseiPet
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                if (Array.IndexOf(args, "--self-test") >= 0) return SelfTest.Run(root);
                bool first;
                using (Mutex mutex = new Mutex(true, "Local\\RalseiDesktopPetV1", out first))
                {
                    if (!first)
                    {
                        IntPtr existing = Native.FindWindow(null, PetWindow.WindowTitle);
                        if (existing != IntPtr.Zero) Native.PostMessage(existing, 0x8001, IntPtr.Zero, IntPtr.Zero);
                        return 0;
                    }
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    using (PetWindow pet = new PetWindow(root, Array.IndexOf(args, "--trace") >= 0, Array.IndexOf(args, "--inspect") >= 0)) Application.Run(pet);
                    mutex.ReleaseMutex();
                }
                return 0;
            }
            catch (Exception ex)
            {
                try { Directory.CreateDirectory(Path.Combine(root, "data")); File.WriteAllText(Path.Combine(root, "data", "last-error.txt"), ex.ToString()); } catch { }
                if (Array.IndexOf(args, "--self-test") < 0)
                    MessageBox.Show("Ralsei 启动失败：\n\n" + ex.Message, "Ralsei 桌宠", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
