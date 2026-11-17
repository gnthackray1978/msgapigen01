using ConfigHelper;
using FTMContextNet;
using GoogleMapsHelpers;
using LoggingLib;
using Microsoft.EntityFrameworkCore;
using MSGSharedData.Data;
using MSGSharedData.Data.Repositories.Helpers;
using MSGSharedData.Data.Services;
using MSGSharedData.Domain.Entities.NonPersistent.RequestQueries;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace TestBed
{
    public class ConsoleConfig : IMSGConfigHelper
    {
        public string GeoCodeAPIKey { get; set; }
        public string AzureDB { get; set; }
        public string ClientURLs { get; set; }
        public string AuthServerUrl { get; set; }
        public string MSGApiGenUrl { get; set; }
        public string GedPath { get; set; }
        public string MSGGenDB01 { get; set; }
        public string MSGGenDB01Local { get; set; }
        public string DNA_Match_File_FileName { get; set; }
        public string DNA_Match_File_Path { get; set; }
        public bool DNA_Match_File_IsEncrypted { get; set; }
        public string FTMConString { get; set; }
        public string PlaceConString { get; set; }
        public string CacheData_FileName { get; set; }
        public string CacheData_Path { get; set; }
        public bool CacheData_IsEncrypted { get; set; }
    }

    class Program
    {

        static void Main(string[] args)
        {
            var c = new MSGConfigHelper();

            var az = new DNAContext(c.AzureDB);

            using var _ = ExportLincsWillsCsvAsync(c.AzureDB, "C:\\Users\\gntha\\Desktop\\genealogy\\LincsWills.csv");

            _.Wait();

            Console.WriteLine("You are welcome!");
            Console.ReadKey();
        }



        public static async Task ExportLincsWillsCsvAsync(string connectionString, string filePath)
        {
            using var context = new WillsContext(connectionString);
            var wills = context.LincsWills
                .AsNoTracking()
                .Where(w => w.Surname != null && w.Surname != "")
                .OrderBy(w => w.Surname)
                .Select(w => new
                {
                    w.Id,
                    w.Year,
                    w.FirstName,
                    w.Surname,
                    w.Place,
                    w.Description,
                    w.Reference,
                    w.Occupation
                });

            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using var writer = new StreamWriter(filePath, false, new UTF8Encoding(true));
            await writer.WriteLineAsync("Id,Year,FirstName,Surname,Place,Description,Reference,Occupation");

            await foreach (var will in wills.AsAsyncEnumerable())
            {
                await writer.WriteLineAsync(string.Join(",",
                    will.Id.ToString(CultureInfo.InvariantCulture),
                    will.Year.ToString(CultureInfo.InvariantCulture),
                    EscapeCsvField(will.FirstName),
                    EscapeCsvField(will.Surname),
                    EscapeCsvField(will.Place),
                    EscapeCsvField(will.Description),
                    EscapeCsvField(will.Reference),
                    EscapeCsvField(will.Occupation)));
            }
        }

        private static string EscapeCsvField(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        }

        private static void TestGenerateDescendantGraph(DNAContext az)
        {
            var b = new DescendantGraphBuilder(az);

            var tree = az.TreeRecord.FirstOrDefault(f => f.Name == "_34_Kennington");

            if (tree != null)
                b.GenerateDescendantGraph(3217);
        }

        private async static void TestFTMLatLngList(DNAContext az)
        {
            var c = new ConsoleConfig() { };


            var b = new DNAAnalyseRepository(c);

            // var tree = az.TreeRecord.FirstOrDefault(f => f.Name == "_34_Kennington");


            var treeDictionary = az.TreeRecord.ToDictionary(p => p.Id, p => p.Name);

            treeDictionary.Add(0, "Unknown");

            var p = new DNASearchParamObj
            {
            //    Groupings = az.TreeRecordMapGroup.ToList(),
                YearStart = 1500,
                YearEnd = 1900,
                Origin = "",
                Location = "wiltshire"

            };


            var tp =  b.FTMLatLngList(p);


        }

        private async static void TestFtmlocsearch(DNAContext az)
        {
            var c = new ConsoleConfig() { };


            var b = new DNAAnalyseRepository(c);

            // var tree = az.TreeRecord.FirstOrDefault(f => f.Name == "_34_Kennington");


            var treeDictionary = az.TreeRecord.ToDictionary(p => p.Id, p => p.Name);

            treeDictionary.Add(0, "Unknown");

            var p = new DNASearchParamObj
            {
             //   Groupings = az.TreeRecordMapGroup.ToList(),
                YearStart = 1500,
                YearEnd = 1900,
                Origin = "",
                Location = "wiltshire"

            };


            var tp = b.FTMLocSearch(p);


            foreach (var x in tp.Result.rows)
            {


                foreach (var xp in x.FTMPersonSummary)
                {
                    if (xp.Surname == "Sumpsion")
                    {
                        Debug.WriteLine(xp.Surname);
                        Debug.WriteLine(x.BirthLat + "," + x.BirthLong);
                    }
                }
            }
        }
    }
}
