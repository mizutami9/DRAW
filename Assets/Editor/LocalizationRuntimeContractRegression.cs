using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DrawBody.Prototype;
using UnityEditor;
using UnityEngine;

namespace DrawBody.EditorTools
{
    // Editor-only: compare the actual LocalizationManager load/format path to
    // the player-only corpus, including language switches and formatted values.
    public static class LocalizationRuntimeContractRegression
    {
        [Serializable] private sealed class Entry { public string key, value; }
        [Serializable] private sealed class Language { public string code; public Entry[] entries; }
        [Serializable] private sealed class Corpus { public Language[] languages; }
        [Serializable] private sealed class Record { public string language, key, text; }
        [Serializable] private sealed class Result
        {
            public string corpusSha256;
            public int languages, loadedValues, formattedValues, speciesCases, bodyPartCases;
            public List<string> errors = new List<string>();
            public List<Record> dynamicMessages = new List<Record>();
        }

        public static void Run()
        {
            string source = Arg("-locale-contract-data");
            string output = Arg("-locale-contract-output");
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(output))
                throw new ArgumentException("Pass -locale-contract-data and -locale-contract-output");
            var result = new Result();
            string previous = LocalizationManager.CurrentLanguageCode;
            try
            {
                byte[] sourceBytes = File.ReadAllBytes(source);
                using (SHA256 sha = SHA256.Create())
                    result.corpusSha256 = BitConverter.ToString(sha.ComputeHash(sourceBytes)).Replace("-", "").ToLowerInvariant();
                var corpus = JsonUtility.FromJson<Corpus>(Encoding.UTF8.GetString(sourceBytes).TrimStart('\uFEFF'));
                foreach (Language language in corpus.languages)
                {
                    LocalizationManager.SetLanguage(language.code);
                    result.languages++;
                    foreach (Entry entry in language.entries)
                    {
                        string actual = LocalizationManager.T(entry.key);
                        result.loadedValues++;
                        if (actual != entry.value) result.errors.Add(language.code + "/" + entry.key + ": runtime differs from resource corpus");
                        MatchCollection matches = Regex.Matches(actual, @"\{(\d+)(?:[^{}]*)\}");
                        if (matches.Count == 0) continue;
                        int highest = 0;
                        foreach (Match match in matches) highest = Math.Max(highest, int.Parse(match.Groups[1].Value));
                        foreach (int count in new[] { 1, 2, 4 })
                        {
                            var args = new object[highest + 1];
                            for (int i = 0; i < args.Length; i++) args[i] = (i + 1) * count * 17.25;
                            try
                            {
                                string expected = string.Format(LocalizationManager.CurrentCulture, actual, args);
                                string formatted = LocalizationManager.Format(entry.key, args);
                                result.formattedValues++;
                                if (formatted != expected || Regex.IsMatch(formatted, @"\{\d+"))
                                    result.errors.Add(language.code + "/" + entry.key + ": formatting failed");
                            }
                            catch (Exception error) { result.errors.Add(language.code + "/" + entry.key + ": " + error.Message); }
                        }
                    }
                    string[] species = { "species_human", "species_cat", "species_bird", "species_turtle", "species_slime" };
                    foreach (string requested in species)
                    foreach (string offered in species)
                    {
                        string message = LocalizationManager.Format("draw_species_swap_request", "PLAYER TWO",
                            LocalizationManager.T(requested), LocalizationManager.T(offered));
                        result.speciesCases++;
                        result.dynamicMessages.Add(new Record { language = language.code, key = "swap/" + requested + "/" + offered, text = message });
                    }
                    foreach (string part in new[] { "torso", "head", "left_arm", "right_arm", "left_leg", "right_leg", "left_wing", "right_wing", "tail", "tail_feather" })
                    {
                        string message = LocalizationManager.Format("msg_part_required", LocalizationManager.T(part));
                        result.bodyPartCases++;
                        result.dynamicMessages.Add(new Record { language = language.code, key = "required/" + part, text = message });
                    }
                }
                if (result.languages != 31 || result.loadedValues != 22103)
                    result.errors.Add("Incomplete language/ID coverage");
            }
            catch (Exception error) { result.errors.Add(error.ToString()); }
            finally
            {
                LocalizationManager.SetLanguage(previous);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
                File.WriteAllText(output, JsonUtility.ToJson(result, true));
            }
            if (result.errors.Count > 0) throw new Exception(string.Join("\n", result.errors));
            Debug.Log("[LOCALIZATION RUNTIME CONTRACT] PASS languages=" + result.languages + " values=" + result.loadedValues
                + " formats=" + result.formattedValues + " species=" + result.speciesCases + " parts=" + result.bodyPartCases);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
