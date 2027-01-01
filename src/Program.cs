using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Сортировка фотографий")]
[assembly: AssemblyDescription("Раскладка фото по папкам Год\\Год-Месяц, поиск дублей и скриншотов")]
[assembly: AssemblyProduct("PhotoSorter")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]

namespace PhotoSorter
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // встроенный браузер отчётов должен рисовать современный HTML, а не IE7
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                    @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                {
                    key.SetValue(System.IO.Path.GetFileName(Application.ExecutablePath), 11001, Microsoft.Win32.RegistryValueKind.DWord);
                }
            }
            catch { }

            Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.ToString(), "Неожиданная ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), "Не удалось запустить приложение", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
