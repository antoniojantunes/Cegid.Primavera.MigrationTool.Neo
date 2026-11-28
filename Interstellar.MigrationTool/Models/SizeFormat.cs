using System;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>Formatação de tamanhos em disco (B, KB, MB, GB).</summary>
    public static class SizeFormat
    {
        public static string Format(long bytes)
        {
            if (bytes <= 0) return "0 KB";
            double value = bytes;
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return unit <= 1 ? $"{value:0} {units[unit]}" : $"{value:0.0} {units[unit]}";
        }
    }
}
