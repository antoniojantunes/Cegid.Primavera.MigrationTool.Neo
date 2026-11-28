using System;
using System.Collections.Generic;
using System.Linq;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Services.Conformity
{
    /// <summary>Um objecto SQL de uso local, candidato a remoção da cópia de trabalho de uma base de dados de empresa.</summary>
    public class LocalObject : ObservableModelBase
    {
        public string CompanyCode { get; set; }
        public string Database { get; set; }
        /// <summary>TABLE, VIEW, PROCEDURE, FUNCTION ou TRIGGER.</summary>
        public string ObjectType { get; set; }
        public string Schema { get; set; }
        public string Name { get; set; }
        /// <summary>Para triggers: a tabela a que pertencem.</summary>
        public string ParentTable { get; set; }
        /// <summary>"Regra" (correspondeu a uma regra) ou "Referência" (não existe na BD de referência).</summary>
        public string Source { get; set; }
        public string Reason { get; set; }
        /// <summary>Objectos que ainda referenciam este e não vão ser removidos (a remoção pode falhar).</summary>
        public string Dependents { get; set; }

        public string DisplayName => string.IsNullOrEmpty(ParentTable) ? $"{Schema}.{Name}" : $"{Schema}.{Name} (tabela {ParentTable})";
        public string TypeLabel
        {
            get
            {
                switch (ObjectType)
                {
                    case "TABLE": return "Tabela";
                    case "VIEW": return "View";
                    case "PROCEDURE": return "Procedure";
                    case "FUNCTION": return "Função";
                    case "TRIGGER": return "Trigger";
                    default: return ObjectType;
                }
            }
        }

        /// <summary>Ordem de remoção: dependentes primeiro (triggers, views, funções, procedures) e tabelas no fim.</summary>
        public int RemovalOrder
        {
            get
            {
                switch (ObjectType)
                {
                    case "TRIGGER": return 0;
                    case "VIEW": return 1;
                    case "FUNCTION": return 2;
                    case "PROCEDURE": return 3;
                    default: return 4;
                }
            }
        }

        private bool _remove;
        public bool Remove
        {
            get => _remove;
            set => SetField(ref _remove, value);
        }
    }

    /// <summary>Resultado da análise de conformidade de todas as empresas seleccionadas.</summary>
    public class ConformityPlan
    {
        private readonly Dictionary<string, List<LocalObject>> _byCompany = new Dictionary<string, List<LocalObject>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Empresas analisadas (assinatura = códigos seleccionados); serve para saber se é preciso voltar a analisar.</summary>
        public string Signature { get; private set; }
        public DateTime? AnalysedAt { get; private set; }
        public bool IsAnalysed => AnalysedAt.HasValue;
        /// <summary>Estado dos scripts de definição (DadosDef) usados na análise; se mudar, a análise tem de ser repetida.</summary>
        public string ReferenceFingerprint { get; private set; }
        public string ReferenceDescription { get; private set; }

        public IEnumerable<LocalObject> All => _byCompany.Values.SelectMany(x => x);

        public IList<LocalObject> For(string companyCode) =>
            _byCompany.TryGetValue(companyCode ?? string.Empty, out var list) ? list : new List<LocalObject>();

        public void Set(string signature, IDictionary<string, List<LocalObject>> results, string referenceFingerprint = null, string referenceDescription = null)
        {
            ReferenceFingerprint = referenceFingerprint;
            ReferenceDescription = referenceDescription;
            _byCompany.Clear();
            foreach (var kv in results) _byCompany[kv.Key] = kv.Value;
            Signature = signature;
            AnalysedAt = DateTime.Now;
        }

        public void Clear()
        {
            _byCompany.Clear();
            Signature = null;
            AnalysedAt = null;
            ReferenceFingerprint = null;
            ReferenceDescription = null;
        }

        public int ToRemoveCount => All.Count(o => o.Remove);
        public int CompaniesWithRemovals => _byCompany.Count(kv => kv.Value.Any(o => o.Remove));
    }
}
