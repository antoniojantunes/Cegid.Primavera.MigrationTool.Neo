using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.Utils;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// Reusable collapsible "artifact card" — the visual equivalent of the
    /// .art-card element in the original HTML prototype: an icon, a title,
    /// a meta line ("10 de 12 seleccionados"), a master checkbox and an
    /// expand/collapse chevron. Concrete content (a GridControl with filters)
    /// is docked into <see cref="ContentPanel"/> by the caller.
    /// </summary>
    public class ArtifactCardBase : XtraUserControl
    {
        private readonly Panel _headerPanel;
        private readonly CheckEdit _chkMaster;
        private readonly SimpleButton _btnExpand;
        private readonly LabelControl _lblIcon;
        private readonly LabelControl _lblTitle;
        private readonly LabelControl _lblMeta;

        public PanelControl ContentPanel { get; }

        /// <summary>Raised when the user clicks the master checkbox (select/deselect every item in the card).</summary>
        public event EventHandler<bool> MasterToggled;

        public bool Expanded { get; private set; }

        public ArtifactCardBase(string iconGlyph, string title)
        {
            Dock = DockStyle.Top;
            Padding = new Padding(0, 0, 0, 10);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            _headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                Padding = new Padding(12, 8, 12, 8),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            _chkMaster = new CheckEdit { Dock = DockStyle.Left, Width = 28 };
            _chkMaster.Properties.Caption = string.Empty;
            _chkMaster.Properties.AllowGrayed = true;
            _chkMaster.CheckedChanged += (s, e) =>
            {
                if (_chkMaster.CheckState != CheckState.Indeterminate)
                    MasterToggled?.Invoke(this, _chkMaster.CheckState == CheckState.Checked);
            };

            _lblIcon = new LabelControl
            {
                Dock = DockStyle.Left,
                Width = 32,
                Text = iconGlyph,
                Appearance = { Font = new Font("Segoe UI Emoji", 14F), TextOptions = { HAlignment = HorzAlignment.Center } }
            };

            // todo o cabeçalho com o mesmo fundo (branco) e um espaço entre o ícone e o texto
            _chkMaster.Properties.Appearance.BackColor = Color.White;
            _chkMaster.Properties.Appearance.Options.UseBackColor = true;
            _lblIcon.Appearance.BackColor = Color.White;
            _lblIcon.Appearance.Options.UseBackColor = true;
            _lblIcon.Width = 40;

            var infoPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 0, 0, 0),
                BackColor = Color.White
            };
            _lblTitle = new LabelControl { Dock = DockStyle.Top, Text = title, Appearance = { Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) } };
            _lblMeta = new LabelControl { Dock = DockStyle.Top, Text = string.Empty, Appearance = { ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5F) } };
            infoPanel.Controls.Add(_lblMeta);
            infoPanel.Controls.Add(_lblTitle);

            _btnExpand = new SimpleButton { Dock = DockStyle.Right, Width = 32, Text = "⌄" };
            _btnExpand.Click += (s, e) => ToggleExpand();

            _headerPanel.Controls.Add(infoPanel);
            _headerPanel.Controls.Add(_btnExpand);
            _headerPanel.Controls.Add(_lblIcon);
            _headerPanel.Controls.Add(_chkMaster);

            ContentPanel = new PanelControl
            {
                Dock = DockStyle.Top,
                Visible = false,
                Height = 320,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple,
                Padding = new Padding(12),
                MinimumSize = new Size(0, 240)
            };
            ContentPanel.Appearance.BackColor = Color.White;
            ContentPanel.Appearance.Options.UseBackColor = true;

            Controls.Add(ContentPanel);
            Controls.Add(_headerPanel);
        }

        public void ToggleExpand()
        {
            Expanded = !Expanded;
            ContentPanel.Visible = Expanded;
            _btnExpand.Text = Expanded ? "⌃" : "⌄";
        }

        /// <summary>Updates the meta line, e.g. "10 de 12 seleccionados".</summary>
        public void SetMeta(string text) => _lblMeta.Text = text;

        /// <summary>Reflects the aggregate selection state (none / some / all) on the master checkbox without raising MasterToggled.</summary>
        public void SetMasterState(int selectedCount, int totalCount)
        {
            if (selectedCount <= 0) _chkMaster.CheckState = CheckState.Unchecked;
            else if (selectedCount >= totalCount) _chkMaster.CheckState = CheckState.Checked;
            else _chkMaster.CheckState = CheckState.Indeterminate;
        }
    }
}
