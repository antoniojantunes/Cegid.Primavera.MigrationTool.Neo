using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Services;
using Interstellar.MigrationTool.WizardPages;

namespace Interstellar.MigrationTool.Forms
{
    /// <summary>
    /// Janela principal: assistente (WizardControl) com boas-vindas e os cinco passos da migração,
    /// no mesmo estilo dos assistentes Primavera (barra azul, cabeçalho branco, botões em português).
    /// </summary>
    public class MainForm : XtraForm
    {
        private const string ProductLine = "ERP Evolution";

        private readonly MigrationSession _session = new MigrationSession();
        private readonly WizardControl _wizard = new WizardControl();

        private WelcomeWizardPage _pageWelcome;
        private AuthLocalPage _pageAuth;
        private SubscricaoPage _pageSub;
        private ArtefactosPage _pageArtefactos;
        private ConformidadePage _pageConformidade;
        private RevisaoPage _pageRevisao;
        private ExecutarPage _pageExecutar;

        // barra de passos no topo: título curto de cada página, pela mesma ordem do assistente
        private readonly StepperBar _stepper = new StepperBar();
        private readonly List<BaseWizardPage> _stepPages = new List<BaseWizardPage>();

        public MainForm()
        {
            Text = "Migração para o Cegid Neo";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(960, 784);   // 720 do assistente + 64 da barra de passos
            MinimumSize = new Size(960, 784);
            // Ícone Cegid: o do executável (ApplicationIcon) aparece na barra de aplicações e no título.
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { /* mantém o ícone por omissão */ }

            _wizard.Dock = DockStyle.Fill;
            _wizard.WizardStyle = WizardStyle.Wizard97;
            _wizard.PreviousText = "< Anterior";
            _wizard.NextText = "Seguinte >";
            _wizard.CancelText = "Cancelar";
            _wizard.FinishText = "Fechar";
            _wizard.HelpText = string.Empty;
            _wizard.ImageWidth = 186;
            _wizard.ImageLayout = ImageLayout.None;

            BuildWizardPages();

            _wizard.CancelClick += (s, e) =>
            {
                e.Cancel = XtraMessageBox.Show("Pretende cancelar a migração?", "Cancelar",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes;
                if (!e.Cancel) Close();
            };
            _wizard.FinishClick += (s, e) => Close();
            _wizard.SelectedPageChanging += Wizard_SelectedPageChanging;
            _wizard.SelectedPageChanged += (s, e) => UpdateStepper();

            Controls.Add(_wizard);
            Controls.Add(_stepper); // adicionada depois: fica por cima (Dock = Top)
            UpdateStepper();

            Shown += (s, e) => RebuildBanner();
            Resize += (s, e) => RebuildBanner();
        }

        /// <summary>A barra azul é desenhada à altura actual da janela (o texto inferior fica sempre no fundo).</summary>
        private void RebuildBanner()
        {
            if (_wizard.ClientSize.Height <= 0) return;
            var old = _wizard.Image;
            // desconta a barra de botões do fundo do assistente (~46 px), para o texto inferior ficar visível
            _wizard.Image = UiKit.SideBanner(186, Math.Max(100, _wizard.ClientSize.Height - 46), ProductLine);
            old?.Dispose();
        }

        private void BuildWizardPages()
        {
            _pageWelcome = new WelcomeWizardPage
            {
                Name = "wizardPageBemVindo",
                Text = "Bem-vindo ao Assistente de Migração para o Cegid Neo",
                IntroductionText = "Este assistente irá guiá-lo pelos passos necessários para migrar artefactos de uma " +
                                   "instalação local Primavera v10 (empresas, utilizadores, reportes e anexos) para uma " +
                                   "subscrição na Cloud." + Environment.NewLine + Environment.NewLine +
                                   "A migração copia os dados: a instalação local não é alterada.",
                ProceedText = "Para continuar, selecione Seguinte.",
            };

            _pageAuth = new AuthLocalPage(_session);
            _pageSub = new SubscricaoPage(_session);
            _pageArtefactos = new ArtefactosPage(_session);
            _pageConformidade = new ConformidadePage(_session);
            _pageRevisao = new RevisaoPage(_session);
            _pageExecutar = new ExecutarPage(_session);

            _wizard.Pages.AddRange(new BaseWizardPage[]
            {
                _pageWelcome, _pageAuth, _pageSub, _pageArtefactos, _pageConformidade, _pageRevisao, _pageExecutar
            });

            _pageExecutar.AllowBack = false; // a execução é um ponto sem retorno fácil

            var steps = new (BaseWizardPage Page, string Title)[]
            {
                (_pageWelcome, "Início"),
                (_pageAuth, "Autenticação local"),
                (_pageSub, "Subscrição destino"),
                (_pageArtefactos, "Artefactos"),
                (_pageConformidade, "Conformidade"),
                (_pageRevisao, "Revisão"),
                (_pageExecutar, "Execução"),
            };
            _stepPages.AddRange(steps.Select(x => x.Page));
            _stepper.SetSteps(steps.Select(x => x.Title));
        }

        private void UpdateStepper()
        {
            var index = _stepPages.IndexOf(_wizard.SelectedPage);
            _stepper.Current = index < 0 ? 0 : index;
        }

        private void Wizard_SelectedPageChanging(object sender, WizardPageChangingEventArgs e)
        {
            // Passo "Autenticação local" -> seguinte: exige autenticação local antes de continuar.
            // Se os campos já estiverem preenchidos, autentica automaticamente.
            if (e.PrevPage == _pageAuth && e.Page != null && !_session.IsLocalAuthenticated && e.Direction == Direction.Forward)
            {
                if (_pageAuth.HasCredentials)
                {
                    if (!_pageAuth.Authenticate())
                        e.Cancel = true; // a página já mostrou o motivo da falha
                }
                else
                {
                    XtraMessageBox.Show("Indique o utilizador e a password e confirme a autenticação local antes de continuar.",
                        "Autenticação necessária", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                }

                if (e.Cancel) return;
            }

            // Passo "Conformidade": a análise corre ao entrar e tem de estar concluída para avançar.
            if (e.Page == _pageConformidade && e.Direction == Direction.Forward)
                _pageConformidade.BeginAnalysisIfNeeded();

            if (e.PrevPage == _pageConformidade && e.Direction == Direction.Forward)
            {
                if (!_pageConformidade.ValidateToLeave(out var conformityMessage))
                {
                    XtraMessageBox.Show(conformityMessage, "Conformidade das bases de dados", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                    return;
                }
            }

            // Passo "Revisão" -> executar: exige email de notificação e pasta de testes válidos.
            if (e.PrevPage == _pageRevisao && e.Page == _pageExecutar && e.Direction == Direction.Forward)
            {
                if (!_pageRevisao.ValidateForExecution(out var message))
                {
                    XtraMessageBox.Show(message, "Dados em falta", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                    return;
                }
            }

            if (e.Page == _pageRevisao)
                _pageRevisao.RefreshSummary();
        }
    }
}
