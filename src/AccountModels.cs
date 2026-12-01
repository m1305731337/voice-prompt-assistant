using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VoicePrompt
{
    internal static class AccountModels
    {
        private static readonly string[] OpenAIModels = { UserSettings.DefaultModel, "gpt-6-luna", "gpt-6.2-sol" };
        private static readonly string[] DeepSeekModels = { UserSettings.DefaultDeepSeekModel, "deepseek-v4-pro" };
        internal static string[] Suggestions(TextProvider provider)
        {
            return provider == TextProvider.DeepSeek ? DeepSeekModels : OpenAIModels;
        }

        // GET /models lists account-visible IDs but supplies no endpoint or modality flags.
        // Surface general text families (including their dated snapshots) in the picker.
        private static readonly Regex TextModel = new Regex(
            @"\A(?:gpt-(?:4o|4\.1|(?:[5-9]|[1-9][0-9]+)(?:\.[0-9]+)?)|o[1-9][0-9]*)" +
            @"(?:-(?:mini|nano|pro|sol|luna|terra|astra))?(?:-[0-9]{4}-[0-9]{2}-[0-9]{2})?\z",
            RegexOptions.CultureInvariant);

        private sealed class Catalog
        {
            public string @object { get; set; }
            public Entry[] data { get; set; }
        }

        private sealed class Entry
        {
            public string id { get; set; }
            public string[] input_modalities { get; set; }
            public string[] output_modalities { get; set; }
        }

        internal static async Task<string[]> ListAsync(TextProvider provider, string apiKey, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, TextApi.BaseUrl(provider) + "/models"))
            {
                string json = await PromptService.SendAsync(request, provider, apiKey, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return ReadModelIds(json, provider);
            }
        }

        internal static string[] ReadModelIds(string json, TextProvider provider)
        {
            string invalid = provider + " 返回的模型列表无法读取，请稍后刷新。";
            Catalog catalog;
            try { catalog = new JavaScriptSerializer().Deserialize<Catalog>(json); }
            catch (ArgumentException) { throw new InvalidOperationException(invalid); }
            catch (FormatException) { throw new InvalidOperationException(invalid); }
            catch (InvalidOperationException) { throw new InvalidOperationException(invalid); }
            if (catalog == null || catalog.@object != "list" || catalog.data == null)
                throw new InvalidOperationException(invalid);

            var ids = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var entry in catalog.data)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id)) continue;
                if (provider == TextProvider.OpenAI &&
                    (!TextModel.IsMatch(entry.id) || entry.id.StartsWith("o1-mini", StringComparison.Ordinal))) continue;
                if (provider == TextProvider.DeepSeek &&
                    ((entry.input_modalities != null && !entry.input_modalities.Contains("text")) ||
                     (entry.output_modalities != null && !entry.output_modalities.Contains("text")))) continue;
                ids.Add(entry.id);
            }
            return Suggestions(provider).Where(ids.Contains).Union(ids, StringComparer.Ordinal).ToArray();
        }
    }
}
