using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Ralsei 桌宠")]
[assembly: System.Reflection.AssemblyProduct("Ralsei 桌宠")]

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
                bool obs = Array.IndexOf(args, "--obs") >= 0;
                bool first;
                using (Mutex mutex = new Mutex(true, "Local\\RalseiDesktopPetV1", out first))
                {
                    if (!first)
                    {
                        IntPtr existing = Native.FindWindow(null, PetWindow.WindowTitle);
                        if (obs)
                        {
                            IntPtr result;
                            if (existing == IntPtr.Zero || Native.SendMessageTimeout(existing, PetWindow.EnableObsMessage,
                                IntPtr.Zero, IntPtr.Zero, 2, 1500, out result) == IntPtr.Zero || result == IntPtr.Zero)
                                MessageBox.Show("请先从托盘退出正在运行的桌宠，再启动新版 Ralsei.exe。", PetWindow.WindowTitle);
                        }
                        else if (existing != IntPtr.Zero) Native.PostMessage(existing, 0x8001, IntPtr.Zero, IntPtr.Zero);
                        return 0;
                    }
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    using (PetWindow pet = new PetWindow(root, Array.IndexOf(args, "--trace") >= 0, Array.IndexOf(args, "--inspect") >= 0))
                    {
                        pet.StartObsForSession = obs;
                        Application.Run(pet);
                    }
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
