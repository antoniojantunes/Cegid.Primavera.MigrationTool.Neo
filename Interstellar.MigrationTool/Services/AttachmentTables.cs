using System.Collections.Generic;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>
    /// Enumerado das tabelas a que um anexo diz respeito (campo Tabela da tabela Anexos),
    /// com o nome legível de cada membro (anx*).
    /// </summary>
    public static class AttachmentTables
    {
        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            [0] = "Bancos", [1] = "Clientes", [2] = "Fornecedores", [3] = "Outros Terceiros", [4] = "Artigos",
            [5] = "Funcionários", [6] = "Sócios", [7] = "Entidades Públicas", [8] = "Actividades Médicas",
            [9] = "Histórico de Doenças Profissionais", [10] = "Acidentes de Trabalho", [11] = "Auditorias",
            [12] = "Consultas SHST", [13] = "Intervenções", [14] = "IRT", [15] = "Estabelecimentos",
            [16] = "Seguros", [17] = "Sindicatos", [18] = "Segurança Social", [19] = "Contratos de Trabalho",
            [20] = "Independentes", [21] = "Obras", [22] = "Contactos", [23] = "Actividades",
            [24] = "Oportunidades de Venda", [25] = "Entidades Externas", [26] = "Projectos", [27] = "Contratos",
            [28] = "Fichas EAP", [29] = "Subsídios", [30] = "Decretos", [31] = "Motivos de Imparidade",
            [32] = "Diários de Trabalho", [33] = "Diários de Trabalho Pendentes", [34] = "Paragens",
            [35] = "Operações de Artigo", [36] = "Fichas Técnicas", [37] = "Centros de Trabalho",
            [38] = "Ordens de Produção", [39] = "Ordens de Compra", [40] = "Compras", [41] = "Vendas",
            [42] = "Internos", [43] = "Documentos Contabilísticos", [44] = "Ocorrências RH",
            [45] = "Factoring — Contratos", [46] = "Factoring — Cessões", [47] = "Factoring — Adiantamentos",
            [48] = "Factoring — Custos Bancários", [49] = "Factoring — Regularizações",
            [50] = "Factoring — Fechos de Contratos", [51] = "Serviços Técnicos — Tipos de Objecto",
            [52] = "Serviços Técnicos — Objectos", [53] = "Serviços Técnicos — Marcas/Modelos",
            [54] = "Serviços Técnicos — Processos", [55] = "Serviços Técnicos — Intervenções",
            [56] = "Serviços Técnicos — Contratos", [57] = "Plano de Prestações", [58] = "Mandatos de Débito Directo",
            [59] = "Contratos (Gestão de Contratos)", [60] = "Orçamentos de Produção",
            [61] = "Operações de Ordem de Fabrico", [62] = "Alternativas de Artigo (Produção)", [63] = "Composições",
            [64] = "Transferências", [65] = "Processos de Importação", [66] = "Processos de Dívida (RH)",
            [67] = "Recepções", [68] = "Expedições", [69] = "Categorias (RH)", [70] = "Objectivos",
            [71] = "Disposições Legais", [72] = "InformaDB", [73] = "Documentos de Equipamento — Transferência Automática",
            [74] = "Documentos de Liquidação (CCT)", [75] = "Documentos de Equipamentos e Activos",
            [76] = "Documentos de Tesouraria", [77] = "Despesas (RH)", [78] = "Parâmetros (Verifactu)",
            [79] = "Visual Time", [80] = "Alterações Orçamentais", [81] = "Pedidos de Segurança Social (RH)",
        };

        /// <summary>Nome legível da tabela, ou "Tabela N" para códigos fora do enumerado.</summary>
        public static string NameOf(int code)
            => Names.TryGetValue(code, out var name) ? name : $"Tabela {code}";
    }
}
