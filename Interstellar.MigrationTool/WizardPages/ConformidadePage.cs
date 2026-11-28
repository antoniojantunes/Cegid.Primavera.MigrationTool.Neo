using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Services;
using Interstellar.MigrationTool.Services.Conformity;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>
    /// Passo "Conformidade": analisa as BDs das empresas seleccionadas (só em leitura) e mostra os objectos SQL de uso local
    /// que serão removidos de uma cópia de trabalho antes do envio. O utilizador revê e aprova a lista (RF-16).
    /// </summary>
    public class ConformidadePage : WizardPage
    {
        private readonly MigrationSession _session;
        private readonly BindingList<LocalObject> _items = new BindingList<LocalObject>();
        private readonly GridControl _grid = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _view;
        private readonly Label _lblStatus = new Label();
        private readonly Label _lblSummary = new Label();
        private readonly SimpleButton _btnAnalyse = new SimpleButton { Text = "Analisar novamente", Width = 150, Dock = DockStyle.Right };
        private readonly SimpleButton _btnRules = new SimpleButton { Text = "Abrir regras…", Width = 120, Dock = DockStyle.Right };
        private readonly ComboBoxEdit _cmbEmpresa = new ComboBoxEdit();
        private readonly SearchControl _search;
        private readonly List<string> _failures = new List<string>();

        public bool IsBusy { get; private set; }

        public ConformidadePage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageConformidade";
            Text = "Conformidade das bases de dados";
            DescriptionText = "Reveja os objectos SQL de uso local que serão removidos das cópias de trabalho antes do envio";
            Padding = new Padding(8, 8, 8, 0);

            var intro = new Label
            {
                Dock = DockStyle.Top, Height = 42, ForeColor = Color.FromArgb(70, 70, 70),
                Text = "Cada empresa seleccionada passa por um processo de conformidade: os objectos marcados são removidos de uma cópia de trabalho " +
                       "temporária da base de dados. A instalação local nunca é alterada. Desmarque o que pretende manter.",
            };

            const int RowHeight = 24; // altura comum a campos e botões, para ficarem alinhados

            // linha de estado: texto à esquerda, botões à direita
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _btnAnalyse.Click += (s, e) => StartAnalysis(true);
            _btnRules.Click += (s, e) => OpenRules();
            var statusRow = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 5, 0, 5) };
            statusRow.Controls.Add(_lblStatus);
            statusRow.Controls.Add(_btnRules);
            statusRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
            statusRow.Controls.Add(_btnAnalyse);

            // filtros: uma só grelha (rótulos na 1.ª linha; campos e botões na 2.ª, todos com a mesma altura)
            _search = new SearchControl { Dock = DockStyle.Fill, Client = _grid, Properties = { NullValuePrompt = "Filtrar objectos…", AutoHeight = false } };
            _cmbEmpresa.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _cmbEmpresa.Properties.AutoHeight = false;
            _cmbEmpresa.Dock = DockStyle.Fill;
            _cmbEmpresa.SelectedIndexChanged += (s, e) => ApplyFilter();
            var btnAll = new SimpleButton { Text = "Todos", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
            var btnNone = new SimpleButton { Text = "Nenhum", Dock = DockStyle.Fill, Margin = new Padding(0) };
            btnAll.Click += (s, e) => SetVisible(true);
            btnNone.Click += (s, e) => SetVisible(false);

            var filters = new TableLayoutPanel { Dock = DockStyle.Top, Height = 16 + RowHeight + 4, ColumnCount = 4, RowCount = 2, Margin = new Padding(0) };
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
            filters.RowStyles.Add(new RowStyle(SizeType.Absolute, RowHeight));
            _search.Margin = new Padding(0, 0, 8, 0);
            _cmbEmpresa.Margin = new Padding(0, 0, 8, 0);
            filters.Controls.Add(CaptionLabel("Pesquisar"), 0, 0);
            filters.Controls.Add(CaptionLabel("Empresa"), 1, 0);
            filters.Controls.Add(_search, 0, 1);
            filters.Controls.Add(_cmbEmpresa, 1, 1);
            filters.Controls.Add(btnAll, 2, 1);
            filters.Controls.Add(btnNone, 3, 1);
            _grid.ForceInitialize();
            _view = (GridView)_grid.MainView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsView.ShowIndicator = false;
            _view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            _view.OptionsBehavior.Editable = true;
            _view.OptionsSelection.EnableAppearanceFocusedCell = false;
            _grid.DataSource = _items;

            var colRemove = _view.Columns.AddVisible(nameof(LocalObject.Remove), "Remover");
            colRemove.Width = 70;
            colRemove.ColumnEdit = new RepositoryItemCheckEdit();
            AddReadOnly(nameof(LocalObject.CompanyCode), "Empresa", 90);
            AddReadOnly(nameof(LocalObject.TypeLabel), "Tipo", 80);
            AddReadOnly(nameof(LocalObject.DisplayName), "Objecto", 250);
            AddReadOnly(nameof(LocalObject.Source), "Origem", 80);
            AddReadOnly(nameof(LocalObject.Reason), "Motivo", 260);
            AddReadOnly(nameof(LocalObject.Dependents), "Referenciado por (fica)", 220);
            _view.RowCellStyle += (s, e) =>
            {
                if (e.Column.FieldName == nameof(LocalObject.Remove)) return;
                if (_view.GetRow(e.RowHandle) is LocalObject o && !string.IsNullOrEmpty(o.Dependents))
                    e.Appearance.ForeColor = Color.FromArgb(180, 110, 0);
            };

            _lblSummary.Dock = DockStyle.Bottom;
            _lblSummary.Height = 26;
            _lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblSummary.Font = new Font("Segoe UI", 9F, FontStyle.Bold);

            var grpList = UiKit.Group("Objectos SQL de uso local", 0);
            grpList.Dock = DockStyle.Fill;
            grpList.Controls.Add(_grid);

            Controls.Add(grpList);
            Controls.Add(_lblSummary);
            Controls.Add(filters);
            Controls.Add(statusRow);
            Controls.Add(intro);

            _items.ListChanged += (s, e) => UpdateSummary();
        }

        private void AddReadOnly(string field, string caption, int width)
        {
            var c = _view.Columns.AddVisible(field, caption);
            c.Width = width;
            c.OptionsColumn.AllowEdit = false;
        }

        private static Control CaptionLabel(string text) => new LabelControl
        {
            Text = text, Dock = DockStyle.Fill,
            Appearance = { ForeColor = Color.Gray, Font = new Font("Segoe UI", 7.5F) },
        };
        // ---- ciclo de vida -----------------------------------------------------------------------

        private List<string> SelectedCompanyCodes() =>
            _session.Data.Companies.Where(c => c.IsSelected).Select(c => c.Code).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Chamado ao entrar na página: analisa se ainda não foi feito (ou se as empresas mudaram).</summary>
        public void BeginAnalysisIfNeeded() => StartAnalysis(false);

        /// <summary>Só se avança com a análise concluída (senão uma BD seguiria sem conformidade).</summary>
        public bool ValidateToLeave(out string message)
        {
            message = null;
            if (SelectedCompanyCodes().Count == 0) return true;
            if (IsBusy) { message = "A análise ainda está a decorrer. Aguarde que termine."; return false; }
            if (_session.Conformity.IsAnalysed && ScriptsChanged())
            {
                message = "O esquema standard de referência mudou desde a análise. Carregue em \"Analisar novamente\" para comparar com a versão mais recente.";
                return false;
            }
            if (!_session.Conformity.IsAnalysed || _session.Conformity.Signature != string.Join("|", SelectedCompanyCodes()))
            {
                message = _failures.Count > 0
                    ? "A análise de conformidade falhou:\r\n" + string.Join("\r\n", _failures.Take(5)) + "\r\n\r\nResolva e carregue em \"Analisar novamente\"."
                    : "A análise de conformidade ainda não foi feita. Carregue em \"Analisar novamente\".";
                return false;
            }
            return true;
        }

        private async void StartAnalysis(bool force)
        {
            if (IsBusy) return;

            var codes = SelectedCompanyCodes();
            var signature = string.Join("|", codes);
            RefreshCompanyFilter(codes);

            if (codes.Count == 0)
            {
                _items.Clear();
                SetStatus("Nenhuma empresa seleccionada — não há bases de dados para analisar.", Color.Gray);
                UpdateSummary();
                return;
            }

            // a análise só se reaproveita se as empresas e os scripts DadosDef continuarem iguais
            if (!force && _session.Conformity.IsAnalysed && _session.Conformity.Signature == signature && !ScriptsChanged())
            {
                Bind();
                return;
            }

            if (force) _session.ConformityRules = ConformityRules.Load(); // volta a ler o ficheiro de regras
            var rules = _session.ConformityRules;

            // nomes de BD e ligações resolvem-se aqui, na thread da interface (usam a plataforma Primavera)
            var jobs = new List<(string Code, string Database, string Conn)>();
            string referenceConn = null;
            string definitionFolder = null;
            try
            {
                if (rules.UseStandardScripts)
                {
                    try { definitionFolder = _session.ResolveDefinitionFolder?.Invoke(); }
                    catch (Exception) { definitionFolder = null; } // sem a API: avisa-se abaixo
                }
                foreach (var code in codes)
                {
                    var db = _session.ResolveCompanyDatabase(code);
                    jobs.Add((code, db, _session.ResolveConnection(db)));
                }
                if (!string.IsNullOrWhiteSpace(rules.ReferenceDatabase)) referenceConn = _session.ResolveConnection(rules.ReferenceDatabase);
            }
            catch (Exception ex)
            {
                _failures.Clear();
                _failures.Add(ex.Message);
                SetStatus("Não foi possível preparar a análise: " + ex.Message, Color.FromArgb(200, 50, 50));
                return;
            }

            // guarda as escolhas já feitas, para não as perder ao repetir a análise
            var previous = _session.Conformity.All.ToDictionary(o => $"{o.CompanyCode}|{o.ObjectType}|{o.Schema}.{o.Name}", o => o.Remove, StringComparer.OrdinalIgnoreCase);

            IsBusy = true;
            _btnAnalyse.Enabled = false;
            _failures.Clear();
            var results = new Dictionary<string, List<LocalObject>>(StringComparer.OrdinalIgnoreCase);
            string referenceWarning = null;
            StandardSchemaInfo schemaInfo = null;
            Cursor = Cursors.WaitCursor;

            try
            {
                await Task.Run(() =>
                {
                    // esquema standard = scripts DadosDef (ESTCOMUM/ESTFKS) e, se configurada, também uma BD de referência
                    HashSet<string> reference = null;
                    var labels = new List<string>();
                    if (rules.UseStandardScripts)
                    {
                        try
                        {
                            // lidos sempre da pasta DadosDef: podem ter mudado desde a última análise
                            schemaInfo = StandardSchema.Load(definitionFolder, rules.ReferenceScripts);
                            if (schemaInfo != null)
                            {
                                reference = new HashSet<string>(schemaInfo.Keys);
                                if (!string.IsNullOrEmpty(schemaInfo.Description)) labels.Add(schemaInfo.Description);
                            }
                            else referenceWarning = "Esquema standard de referência não encontrado — só se aplicam as regras por nome.";
                        }
                        catch (Exception ex) { referenceWarning = "Não foi possível ler o esquema standard de referência: " + ex.Message; }
                    }
                    if (referenceConn != null)
                    {
                        try
                        {
                            var fromDb = ConformityScanner.ReadObjectKeys(referenceConn);
                            if (reference == null) reference = fromDb; else reference.UnionWith(fromDb);
                            labels.Add("BD " + rules.ReferenceDatabase);
                        }
                        catch (Exception ex) { referenceWarning = $"BD de referência {rules.ReferenceDatabase} indisponível: {ex.Message}"; }
                    }
                    if (labels.Count > 0) rules.ReferenceLabel = string.Join(" + ", labels);

                    int done = 0;
                    foreach (var job in jobs)
                    {
                        BeginInvoke(new Action(() => SetStatus($"A analisar {job.Code} ({done + 1}/{jobs.Count})…", Color.Gray)));
                        try { results[job.Code] = ConformityScanner.Scan(job.Conn, job.Database, job.Code, rules, reference); }
                        catch (Exception ex) { lock (_failures) _failures.Add($"{job.Code}: {ex.Message}"); }
                        done++;
                    }
                });
            }
            finally
            {
                IsBusy = false;
                _btnAnalyse.Enabled = true;
                Cursor = Cursors.Default;
            }

            if (_failures.Count > 0)
            {
                _session.Conformity.Clear();
                _items.Clear();
                SetStatus($"A análise falhou em {_failures.Count} empresa(s): {_failures[0]}", Color.FromArgb(200, 50, 50));
                return;
            }

            foreach (var o in results.Values.SelectMany(x => x))
                if (previous.TryGetValue($"{o.CompanyCode}|{o.ObjectType}|{o.Schema}.{o.Name}", out var keep)) o.Remove = keep;

            _session.Conformity.Set(signature, results, schemaInfo?.Fingerprint, schemaInfo?.Description);
            Bind();
            if (referenceWarning != null) SetStatus(_lblStatus.Text + "  ⚠ " + referenceWarning, Color.FromArgb(180, 110, 0));
        }

        /// <summary>True se os scripts DadosDef mudaram desde a análise (compara com o disco, sem os ler).</summary>
        private bool ScriptsChanged()
        {
            var rules = _session.ConformityRules;
            if (rules == null || !rules.UseStandardScripts) return false;
            string current = null;
            try { current = StandardSchema.Fingerprint(_session.ResolveDefinitionFolder?.Invoke(), rules.ReferenceScripts); }
            catch (Exception) { /* sem pasta: trata-se como "sem scripts" */ }
            return !string.Equals(current, _session.Conformity.ReferenceFingerprint, StringComparison.Ordinal);
        }

        private void Bind()
        {
            _items.RaiseListChangedEvents = false;
            _items.Clear();
            foreach (var o in _session.Conformity.All) _items.Add(o);
            _items.RaiseListChangedEvents = true;
            _items.ResetBindings();

            int total = _items.Count;
            SetStatus(total == 0
                ? "Análise concluída: não foram encontrados objectos de uso local."
                : $"Análise concluída em {_session.Conformity.AnalysedAt:HH:mm:ss}: {total} objectos encontrados" +
                  (string.IsNullOrEmpty(_session.Conformity.ReferenceDescription) ? "." : $" (esquema standard: {_session.Conformity.ReferenceDescription}).")
                , Color.FromArgb(40, 140, 70));
            UpdateSummary();
            ApplyFilter();
        }

        private void RefreshCompanyFilter(List<string> codes)
        {
            _cmbEmpresa.Properties.Items.Clear();
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            foreach (var c in codes) _cmbEmpresa.Properties.Items.Add(c);
            _cmbEmpresa.SelectedIndex = 0;
        }

        private void ApplyFilter()
        {
            _view.ActiveFilterString = _cmbEmpresa.SelectedIndex > 0
                ? $"[{nameof(LocalObject.CompanyCode)}] = '{_cmbEmpresa.Text}'"
                : string.Empty;
        }

        private void SetVisible(bool value)
        {
            for (int i = 0; i < _view.DataRowCount; i++)
                if (_view.GetRow(i) is LocalObject o) o.Remove = value;
        }

        private void UpdateSummary()
        {
            int total = _items.Count;
            int marked = _items.Count(o => o.Remove);
            int companies = _items.Where(o => o.Remove).Select(o => o.CompanyCode).Distinct().Count();
            _lblSummary.Text = total == 0
                ? string.Empty
                : $"{marked} de {total} objectos marcados para remoção, em {companies} empresa(s).";
        }

        private void SetStatus(string text, Color color)
        {
            _lblStatus.Text = text;
            _lblStatus.ForeColor = color;
        }

        private void OpenRules()
        {
            var path = _session.ConformityRules?.FilePath ?? ConformityRules.DefaultPath;
            try
            {
                if (!System.IO.File.Exists(path)) _session.ConformityRules = ConformityRules.Load();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show($"Não foi possível abrir o ficheiro de regras:\r\n{path}\r\n\r\n{ex.Message}", "Regras de conformidade",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
