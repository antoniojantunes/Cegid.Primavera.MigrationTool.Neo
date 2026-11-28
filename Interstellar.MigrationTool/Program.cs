using System;
using System.Windows.Forms;
using DevExpress.LookAndFeel;
using DevExpress.Skins;
using Interstellar.MigrationTool.Forms;

namespace Interstellar.MigrationTool
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // As assemblies Primavera v10 são carregadas da pasta APL da instalação.
            Interstellar.MigrationTool.Services.PrimaveraEnvironment.RegisterAssemblyResolver();

            // Tipo de letra dos assistentes Primavera.
            DevExpress.XtraEditors.WindowsFormsSettings.DefaultFont = new System.Drawing.Font("Tahoma", 8.25F);

            // DevExpress v21.2 bootstrap — clean, light skin close to the original HTML's palette.
            DevExpress.XtraEditors.WindowsFormsSettings.ForceDirectXPaint();
            UserLookAndFeel.Default.SetSkinStyle(SkinStyle.Office2019Colorful);

            DevExpress.XtraEditors.WindowsFormsSettings.SetPerMonitorDpiAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.Run(new MainForm());
        }
    }
}
