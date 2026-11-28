using System;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>Um anexo individual (linha da tabela Anexos de uma empresa).</summary>
    public class AttachmentFileItem : ObservableModelBase
    {
        public string Id { get; set; }
        public string FileName { get; set; }      // FicheiroOrig
        public string Description { get; set; }   // Descricao
        public string RecordKey { get; set; }     // Chave do registo a que o anexo pertence
        public DateTime Date { get; set; }
        public string User { get; set; }

        /// <summary>Tamanho do ficheiro na pasta de anexos (0 se o ficheiro não existir em disco).</summary>
        public long SizeBytes { get; set; }
        public bool HasFile { get; set; }
        /// <summary>Caminho completo do ficheiro na pasta de anexos (vazio se não existir).</summary>
        public string DiskPath { get; set; }
        public string SizeLabel => HasFile ? SizeFormat.Format(SizeBytes) : "— (sem ficheiro)";

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }
}
