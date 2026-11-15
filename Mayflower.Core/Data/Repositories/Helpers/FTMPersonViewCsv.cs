using FTMContextNet.Domain.Entities.Persistent.Cache;
using MSGSharedData.Data;
using MSGSharedData.Domain.Entities.NonPersistent.RequestQueries;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MSGSharedData.Data.Repositories.Helpers
{
    public static class FTMPersonViewCsv
    {
        // Returns a CSV header line.
        public static string ToCsvHeader() =>
            "\"Id\",\"PersonId\",\"FirstName\",\"Surname\",\"BirthYear\",\"Location\",\"Lat\",\"Lng\",\"AltLocation\",\"AltLat\",\"AltLong\",\"Origin\",\"DirectAncestor\",\"LinkedLocations\"";

        // Escape a single field (double quotes doubled, field wrapped in quotes).
        private static string Escape(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return "\"\"";

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        // Convert a single FTMPersonView to a CSV line.
        public static string ToCsvRecord(this FTMPersonView p)
        {
            return string.Join(",",
                Escape(p.Id.ToString()),
                Escape(p.PersonId.ToString()),
                Escape(p.FirstName),
                Escape(p.Surname),
                Escape(p.YearStart.ToString()),
                //Escape(p.YearEnd.ToString()),
                Escape(p.Location),
                Escape(ConvertDecimal(p.Lat)),
                Escape(ConvertDecimal(p.Lng)),
                Escape(p.AltLocation),
                Escape(ConvertDecimal(p.AltLat)),
                Escape(ConvertDecimal(p.AltLong)),
                Escape(p.Origin),
                Escape(p.DirectAncestor ? "1" : "0"),
                Escape(p.LinkedLocations)
            );
        }

        // Convert nullable/decimal to invariant string
        private static string ConvertDecimal(object? d)
        {
            if (d == null) return "";
            return Convert.ToDecimal(d).ToString(CultureInfo.InvariantCulture);
        }

        // Convert an enumerable to CSV string. Keeps query deferred until enumeration.
        public static string ToCsv(this IEnumerable<FTMPersonView> persons, bool includeHeader = true)
        {
            var sb = new StringBuilder();
            if (includeHeader) sb.AppendLine(ToCsvHeader());

            foreach (var p in persons
                .Where(w=>!w.Origin.Contains("pat") 
                            && w.FirstName != "" 
                            && w.Surname != "" 
                            && w.Origin !="" 
                            && w.YearStart !=0 
                            && !w.FirstName.ToLower().Contains("unknown")
                            && w.Surname.ToLower() != "smith"
                            && w.Surname.ToLower() != "jones"))

                sb.AppendLine(p.ToCsvRecord());

            return sb.ToString();
        }

        // Async helper to save CSV to file.
        public static async Task SaveCsvAsync(this IEnumerable<FTMPersonView> persons, string filePath, bool includeHeader = true, CancellationToken ct = default)
        {
            var csv = persons.ToCsv(includeHeader);
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            await File.WriteAllTextAsync(filePath, csv, Encoding.UTF8, ct).ConfigureAwait(false);
        }
    }
}