using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;

namespace Interstellar.MigrationTool.Services.Conformity
{
    /// <summary>
    /// Analisa (só em leitura, sobre o catálogo) uma base de dados de empresa e identifica os objectos SQL de uso local
    /// segundo as regras. Não altera nada.
    /// </summary>
    public static class ConformityScanner
    {
        private const string ObjectsSql =
            "select o.object_id, o.type, o.name, s.name as sch, p.name as parent, ps.name as parent_sch " +
            "from sys.objects o " +
            "join sys.schemas s on s.schema_id = o.schema_id " +
            "left join sys.objects p on p.object_id = o.parent_object_id and o.type = 'TR' " +
            "left join sys.schemas ps on ps.schema_id = p.schema_id " +
            "where o.is_ms_shipped = 0 and o.type in ('U','V','P','FN','IF','TF','TR')";

        // quem referencia quem (views, procedures, funções, triggers) e chaves estrangeiras
        private const string DependenciesSql =
            "select ro.name as rname, rs.name as rsch, ro.type as rtype, t.name as tname, ts.name as tsch " +
            "from sys.sql_expression_dependencies d " +
            "join sys.objects ro on ro.object_id = d.referencing_id " +
            "join sys.schemas rs on rs.schema_id = ro.schema_id " +
            "join sys.objects t on t.object_id = d.referenced_id " +
            "join sys.schemas ts on ts.schema_id = t.schema_id " +
            "where ro.is_ms_shipped = 0 and d.referencing_id <> d.referenced_id";

        private const string ForeignKeysSql =
            "select pt.name as pname, ps.name as psch, rt.name as rname, rs.name as rsch " +
            "from sys.foreign_keys fk " +
            "join sys.objects pt on pt.object_id = fk.parent_object_id join sys.schemas ps on ps.schema_id = pt.schema_id " +
            "join sys.objects rt on rt.object_id = fk.referenced_object_id join sys.schemas rs on rs.schema_id = rt.schema_id";

        public static string TypeOf(string sqlType)
        {
            switch ((sqlType ?? string.Empty).Trim())
            {
                case "U": return "TABLE";
                case "V": return "VIEW";
                case "P": return "PROCEDURE";
                case "FN": case "IF": case "TF": return "FUNCTION";
                case "TR": return "TRIGGER";
                default: return null;
            }
        }

        public static string Key(string type, string schema, string name) => $"{type}|{schema}.{name}".ToLowerInvariant();

        /// <summary>Conjunto "tipo|schema.nome" dos objectos de uma BD (usado como referência).</summary>
        public static HashSet<string> ReadObjectKeys(string connectionString)
        {
            var keys = new HashSet<string>();
            foreach (DataRow r in Query(connectionString, ObjectsSql).Rows)
            {
                var type = TypeOf(Convert.ToString(r["type"]));
                if (type != null) keys.Add(Key(type, Convert.ToString(r["sch"]), Convert.ToString(r["name"])));
            }
            return keys;
        }

        public static List<LocalObject> Scan(string connectionString, string database, string companyCode, ConformityRules rules, HashSet<string> reference)
        {
            var objects = Query(connectionString, ObjectsSql);
            var found = new List<LocalObject>();
            var flaggedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1) tabelas, views, procedures, funções (os triggers vêm depois, por causa das tabelas marcadas)
            foreach (DataRow r in objects.Rows)
            {
                var type = TypeOf(Convert.ToString(r["type"]));
                if (type == null || type == "TRIGGER") continue;
                var o = Evaluate(r, type, rules, reference, database, companyCode);
                if (o == null) continue;
                found.Add(o);
                if (type == "TABLE") flaggedTables.Add($"{o.Schema}.{o.Name}");
            }

            // 2) triggers: os das tabelas marcadas caem com a tabela, não se listam à parte
            foreach (DataRow r in objects.Rows)
            {
                if (TypeOf(Convert.ToString(r["type"])) != "TRIGGER") continue;
                var parentKey = $"{Convert.ToString(r["parent_sch"])}.{Convert.ToString(r["parent"])}";
                if (flaggedTables.Contains(parentKey)) continue;
                var o = Evaluate(r, "TRIGGER", rules, reference, database, companyCode);
                if (o != null) found.Add(o);
            }

            AddDependents(connectionString, found, flaggedTables);

            return found
                .OrderBy(o => o.ObjectType == "TABLE" ? 0 : 1)
                .ThenBy(o => o.ObjectType)
                .ThenBy(o => o.Schema)
                .ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static LocalObject Evaluate(DataRow r, string type, ConformityRules rules, HashSet<string> reference, string database, string company)
        {
            var name = Convert.ToString(r["name"]);
            var schema = Convert.ToString(r["sch"]);

            // o que existe na BD de referência é esquema standard: nunca é "uso local"
            if (reference != null && reference.Contains(Key(type, schema, name))) return null;

            string reason;
            string source;
            bool selected;
            if (rules.Matches(type, name, out reason))
            {
                source = "Regra";
                selected = true;
            }
            else if (reference != null && !reference.Contains(Key(type, schema, name)) && !rules.Keep.Any(k => k.IsMatch(name)))
            {
                source = "Referência";
                reason = string.IsNullOrWhiteSpace(rules.ReferenceLabel) ? "Não existe no esquema standard" : $"Não existe no esquema standard ({rules.ReferenceLabel})";
                selected = rules.ReferenceDefaultSelected;
            }
            else return null;

            return new LocalObject
            {
                CompanyCode = company,
                Database = database,
                ObjectType = type,
                Schema = schema,
                Name = name,
                ParentTable = r["parent"] is DBNull ? null : Convert.ToString(r["parent"]),
                Source = source,
                Reason = reason,
                Remove = selected,
            };
        }

        /// <summary>
        /// Quem referencia cada objecto a remover e NÃO vai ser removido (views, procedures, funções, triggers, chaves estrangeiras).
        /// Chave do resultado: "schema.nome" do objecto a remover.
        /// </summary>
        public static Dictionary<string, List<string>> FindDependents(string connectionString, IEnumerable<LocalObject> removing)
        {
            var targets = new HashSet<string>(removing.Select(o => $"{o.Schema}.{o.Name}"), StringComparer.OrdinalIgnoreCase);
            var dependents = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (targets.Count == 0) return dependents;

            void Add(string target, string who)
            {
                if (!targets.Contains(target)) return;
                if (!dependents.TryGetValue(target, out var list)) dependents[target] = list = new List<string>();
                if (!list.Contains(who)) list.Add(who);
            }

            foreach (DataRow r in Query(connectionString, DependenciesSql).Rows)
            {
                var referencing = $"{Convert.ToString(r["rsch"])}.{Convert.ToString(r["rname"])}";
                if (targets.Contains(referencing)) continue; // também vai ser removido
                Add($"{Convert.ToString(r["tsch"])}.{Convert.ToString(r["tname"])}", referencing);
            }
            foreach (DataRow r in Query(connectionString, ForeignKeysSql).Rows)
            {
                var parent = $"{Convert.ToString(r["psch"])}.{Convert.ToString(r["pname"])}";
                if (targets.Contains(parent)) continue;
                Add($"{Convert.ToString(r["rsch"])}.{Convert.ToString(r["rname"])}", parent + " (chave estrangeira)");
            }
            return dependents;
        }

        /// <summary>Na análise: marca cada candidato com quem o referencia e fica (e desmarca-o por omissão).</summary>
        private static void AddDependents(string connectionString, List<LocalObject> found, HashSet<string> flaggedTables)
        {
            if (found.Count == 0) return;
            Dictionary<string, List<string>> dependents;
            try { dependents = FindDependents(connectionString, found); }
            catch (SqlException) { return; } // sem permissões para ler dependências: a lista fica sem essa informação

            foreach (var o in found)
                if (dependents.TryGetValue($"{o.Schema}.{o.Name}", out var list))
                {
                    o.Dependents = string.Join(", ", list.Take(4)) + (list.Count > 4 ? $" (+{list.Count - 4})" : string.Empty);
                    // referenciado por objectos que ficam: provavelmente é esquema standard, por isso não se propõe a remoção
                    o.Remove = false;
                }
        }
        private static DataTable Query(string connectionString, string sql)
        {
            using (var adapter = new SqlDataAdapter(sql, connectionString))
            {
                adapter.SelectCommand.CommandTimeout = 120;
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }
    }
}
