using System;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
[assembly:AssemblyTitle("Устный помощник")]
[assembly:AssemblyVersion("1.1.0.0")]
namespace Oral {
static class App {
    [STAThread] static void Main(string[] args){
        using(var mutex=new Mutex(true,@"Local\OralHelper.App",out bool created)){
            if(!created){MessageBox.Show("Устный помощник уже запущен.");return;}
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
}
