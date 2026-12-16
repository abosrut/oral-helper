using System;
using System.Text;
using System.Windows.Forms;
using System.Linq;
using Oral;
internal static class GuiSmoke {
    [STAThread] static int Main(){
        Console.OutputEncoding=new UTF8Encoding(false);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var f=new MainForm()){
            f.Show();Application.DoEvents();
            var box=f.Controls.OfType<TextBox>().First(t=>t.AccessibleName=="Вопрос вручную");
            box.Text="Що таке військова присяга?";
            f.Controls.OfType<Button>().First(b=>b.Text=="Ответить").PerformClick();Application.DoEvents();
            string answer=f.Controls.OfType<TextBox>().First(t=>t.ReadOnly).Text;
            if(!answer.Contains("клятва")||Application.OpenForms.OfType<PanelForm>().Count()!=1)throw new Exception("No answer or overlay");
            Console.WriteLine("Question, overlay and answer OK");f.Close();
        }
        using(var w=new Wizard()){
            w.Show();Application.DoEvents();
            if(!w.Controls.OfType<Button>().Any(b=>b.Text=="Установить"))throw new Exception("No setup button");
            Console.WriteLine("Setup wizard rendered");w.Close();
        }
        return 0;
    }
}
