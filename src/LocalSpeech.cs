using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VoicePrompt
{
    internal static class LocalSpeech
    {
        private const string Engine = "sherpa-onnx-offline.exe";
        private const string Package = "sherpa-onnx-v2.0.3-win-x64-shared-MT-Release-no-tts";
        private const string Release = "https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.3/";
        private const string Model = "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/2365baeacb507f821a0c8120fcee3d484dba7a07/";
        private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VoicePromptAssistant", "speech", "sherpa-2.0.3-sensevoice-int8");
        private static readonly SemaphoreSlim PrepareGate = new SemaphoreSlim(1, 1);

        // Release SHA-256 list: https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.3/checksum.txt
        // Model checksums: pinned Hugging Face revision above (ONNX LFS SHA-256 plus tokens.txt).
        // Expected file sizes keep the quick UI readiness check off the large-file hash path.
        private sealed class Asset
        {
            public readonly string Name, Hash;
            public readonly long Bytes;
            public Asset(string name, long bytes, string hash) { Name = name; Bytes = bytes; Hash = hash; }
        }

        private static readonly Asset[] RuntimeFiles = {
            new Asset(Engine, 3572736, "1D1937CE8DF53ED6321A6ACC6D13C30FD64EB08330041BA249D152E5B7823831"),
            new Asset("onnxruntime.dll", 17799168, "7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25"),
            new Asset("onnxruntime_providers_shared.dll", 104960, "551D0E1FE4C227D8542314BA718D52F4379E0C7BFE729A37C59833A884E27B4D")
        };
        private static readonly Asset[] ModelFiles = {
            new Asset("model.int8.onnx", 239233841, "C71F0CE00BEC95B07744E116345E33D8CBBE08CEF896382CF907BF4B51A2CD51"),
            new Asset("tokens.txt", 315894, "F449EB28DC567533D7FA59BE34E2ABCA8784F771850C78A47FB731A31429A1DC")
        };
        private static readonly Asset Archive = new Asset(Package + ".tar.bz2", 30850705,
            "E1536DB1FCD1DDE829F3CF26DFDBF60909AEE6984983F6CD16B03B1352AC43FC");

        public static bool IsReady
        {
            get { return RuntimeFiles.Concat(ModelFiles).All(f => HasSize(Root, f)); }
        }

        public static void CleanupAbandonedAudio()
        {
            if (!Directory.Exists(Root)) return;
            try
            {
                foreach (var session in new DirectoryInfo(Root).GetDirectories("audio-*"))
                {
                    Guid id;
                    if (!Guid.TryParseExact(session.Name.Substring(6), "N", out id) ||
                        (session.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    try
                    {
                        using (LockSession(session.FullName))
                        {
                            foreach (var wave in session.GetFiles("*.wav"))
                            {
                                int n;
                                string stem = Path.GetFileNameWithoutExtension(wave.Name);
                                if (Int32.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                                    && stem == n.ToString("D5", CultureInfo.InvariantCulture)) wave.Delete();
                            }
                            session.Delete(false);
                        }
                    }
                    catch (IOException) { } // Live recording, running decoder, or unexpected file.
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static FileStream LockSession(string directory)
        {
            return new FileStream(directory + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.DeleteOnClose);
        }

        private static bool HasSize(string directory, Asset file)
        {
            var info = new FileInfo(Path.Combine(directory, file.Name));
            return info.Exists && info.Length == file.Bytes;
        }

        private static bool Verified(string directory, Asset file)
        {
            if (!HasSize(directory, file)) return false;
            using (var hash = SHA256.Create())
            using (var input = File.OpenRead(Path.Combine(directory, file.Name)))
            {
                return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "") == file.Hash;
            }
        }

        public static Task PrepareAsync(IProgress<string> progress, CancellationToken token)
        {
            return Task.Run(delegate {
                PrepareGate.Wait(token);
                try { Prepare(progress, token); }
                finally { PrepareGate.Release(); }
            }, token);
        }

        private static void Prepare(IProgress<string> progress, CancellationToken token)
        {
            if (!Environment.Is64BitOperatingSystem)
                throw new PlatformNotSupportedException("本地语音引擎需要 64 位 Windows。");
            Directory.CreateDirectory(Root);
            string stage = Directory.CreateDirectory(Path.Combine(Root, "setup-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                if (progress != null) progress.Report("正在检查本地语音文件…");
                if (!RuntimeFiles.All(f => Verified(Root, f)))
                {
                    Download(stage, Archive, Release, "语音引擎", progress, token);
                    string members = String.Join(" ", RuntimeFiles.Select(f => Package + "/bin/" + f.Name));
                    Run(SystemTool("tar.exe"), "-xf " + Archive.Name + " --strip-components 2 " + members,
                        stage, token, null, "解压语音引擎失败。");
                    foreach (Asset file in RuntimeFiles) Publish(stage, file);
                }
                foreach (Asset file in ModelFiles)
                {
                    token.ThrowIfCancellationRequested();
                    if (Verified(Root, file)) continue;
                    Download(stage, file, Model, file.Name == "tokens.txt" ? "中文词表" : "中文语音模型", progress, token);
                    Publish(stage, file);
                }
            }
            finally { Directory.Delete(stage, true); }
        }

        private static void Publish(string stage, Asset file)
        {
            if (!Verified(stage, file)) throw new InvalidDataException(file.Name + " 校验失败，请重试准备。");
            string source = Path.Combine(stage, file.Name);
            string target = Path.Combine(Root, file.Name);
            try
            {
                if (File.Exists(target)) File.Replace(source, target, null);
                else File.Move(source, target);
            }
            catch (IOException) { if (!Verified(Root, file)) throw; }
        }

        private static string SystemTool(string name)
        {
            string path = Path.Combine(Environment.SystemDirectory, name);
            if (!File.Exists(path))
                throw new FileNotFoundException("Windows 缺少 " + name + "，请使用 Windows 10 1803 或更新版本。");
            return path;
        }

        private static void Download(string stage, Asset file, string baseUrl, string label,
            IProgress<string> progress, CancellationToken token)
        {
            int last = -1;
            Action report = delegate {
                if (progress == null) return;
                var info = new FileInfo(Path.Combine(stage, file.Name));
                int percent = info.Exists ? (int)Math.Min(100L, info.Length * 100L / file.Bytes) : 0;
                if (percent == last) return;
                last = percent;
                progress.Report("正在下载" + label + " " + percent + "%（" +
                    (file.Bytes / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB）");
            };
            report();
            string arguments = "--disable --fail --silent --show-error --location --proto =https --proto-redir =https " +
                "--connect-timeout 20 --speed-limit 128 --speed-time 60 --retry 2 --output " + file.Name + " " + baseUrl + file.Name;
            Run(SystemTool("curl.exe"), arguments, stage, token, report, label + "下载失败，请检查到 " + new Uri(baseUrl).Host + " 的连接后重试。");
            if (!Verified(stage, file)) throw new InvalidDataException(label + "下载校验失败，请重试准备。");
        }

        private static string Run(string executable, string arguments, string directory,
            CancellationToken token, Action tick, string error)
        {
            token.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(executable, arguments) {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = new Process { StartInfo = start })
            {
                process.Start();
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                try
                {
                    while (!process.WaitForExit(200))
                    {
                        token.ThrowIfCancellationRequested();
                        if (tick != null) tick();
                    }
                    token.ThrowIfCancellationRequested();
                    Task.WaitAll(output, drain);
                    if (process.ExitCode != 0) throw new InvalidOperationException(error);
                    return output.Result;
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        process.WaitForExit();
                    }
                }
            }
        }

        public static Task<string> TranscribeAsync(string wavPath, CancellationToken token)
        {
            return TranscribeAsync(wavPath, token, null);
        }

        public static Task<string> TranscribeAsync(string wavPath, CancellationToken token, IProgress<string> progress)
        {
            return Task.Run(delegate {
                if (!IsReady) throw new InvalidOperationException("请先准备本地语音模型。");
                // ASCII relative filenames keep native CLI paths independent of the user's Windows code page.
                string session = "audio-" + Guid.NewGuid().ToString("N");
                string directory = Path.Combine(Root, session);
                using (LockSession(directory))
                {
                    Directory.CreateDirectory(directory);
                    try
                    {
                        var results = new List<string>();
                        var group = new List<string>(4);
                        // The CLI returns one batch at a time. Show the first utterance
                        // early, then share model loads across the remaining chunks.
                        int batchSize = progress == null ? 4 : 1;
                        foreach (string name in SpeechAudio.Segments(wavPath, directory, token))
                        {
                            group.Add(session + "/" + name);
                            if (group.Count < batchSize) continue;
                            Recognize(group, results, token, progress);
                            group.Clear();
                            batchSize = 4;
                        }
                        if (group.Count > 0) Recognize(group, results, token, progress);
                        token.ThrowIfCancellationRequested();
                        return String.Join(Environment.NewLine, results);
                    }
                    finally { Directory.Delete(directory, true); }
                }
            }, token);
        }

        private static void Recognize(List<string> files, List<string> results, CancellationToken token,
            IProgress<string> progress)
        {
            string args = "--tokens=tokens.txt --sense-voice-model=model.int8.onnx --sense-voice-language=auto " +
                "--sense-voice-use-itn=true --num-threads=" + Math.Min(4, Environment.ProcessorCount) +
                " " + String.Join(" ", files);
            string output = Run(Path.Combine(Root, Engine), args, Root, token, null, "本地语音识别失败，请检查录音格式或重新准备模型。");
            var json = new JavaScriptSerializer();
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length != files.Count) throw new InvalidDataException("语音引擎返回的片段数量有误，请重试转写。");
            int previousCount = results.Count;
            foreach (string line in lines)
            {
                var record = json.Deserialize<Dictionary<string, object>>(line);
                object text;
                if (record == null || !record.TryGetValue("text", out text) || !(text is string))
                    throw new InvalidDataException("无法读取语音识别结果。");
                string words = ((string)text).Trim();
                if (words.Length > 0) results.Add(words);
            }
            token.ThrowIfCancellationRequested();
            if (progress != null && results.Count > previousCount)
                progress.Report(String.Join(Environment.NewLine, results));
        }
    }
}
