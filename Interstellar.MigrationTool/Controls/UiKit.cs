using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using DevExpress.XtraEditors;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// Elementos visuais partilhados, para seguir o aspecto dos assistentes Primavera
    /// (barra lateral azul, grupos leves com título, formulários com rótulo à esquerda).
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Blue = Color.FromArgb(0, 84, 255);
        public static readonly Color LabelGray = Color.FromArgb(90, 90, 90);
        public const int LabelWidth = 120;
        public const int EditorWidth = 300;

        public static GroupControl Group(string text, int height)
        {
            return new GroupControl
            {
                Text = text,
                Dock = DockStyle.Top,
                Height = height,
                GroupStyle = DevExpress.Utils.GroupStyle.Light,
                Padding = new Padding(6, 4, 6, 6),
            };
        }

        /// <summary>Formulário compacto: rótulo à esquerda, editor com largura fixa.</summary>
        public static TableLayoutPanel Form(params (string Label, Control Editor)[] rows)
        {
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = rows.Length,
                Padding = new Padding(6, 6, 6, 0),
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, EditorWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < rows.Length; i++)
            {
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
                var label = new LabelControl
                {
                    Text = rows[i].Label + ":",
                    Anchor = AnchorStyles.Left,
                    Appearance = { ForeColor = LabelGray },
                };
                var editor = rows[i].Editor;
                editor.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                editor.Margin = new Padding(0, 3, 0, 3);
                table.Controls.Add(label, 0, i);
                table.Controls.Add(editor, 1, i);
            }
            return table;
        }

        /// <summary>Barra lateral azul das páginas de boas-vindas/resultado, desenhada à altura pedida.</summary>
        public static Bitmap SideBanner(int width, int height, string productLine)
        {
            var bmp = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Blue);

                using (var brand = new Font("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Point))
                using (var brandBold = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Point))
                using (var line = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Point))
                using (var white = new SolidBrush(Color.White))
                {
                    g.DrawString("cegid", brandBold, white, 16, 14);
                    g.DrawString("Primavera", brand, white, 16 + g.MeasureString("cegid", brandBold).Width - 6, 14);
                    g.DrawString(productLine, line, white, 16, height - 44);
                }
            }
            return bmp;
        }
    }
}
