using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VoicePrompt
{
    internal sealed class PromptHistoryEntry
    {
        public Guid Id { get; set; }
        public Guid SessionId { get; set; }
        public DateTime SavedUtc { get; set; }
        public string Original { get; set; }
        public string Prompt { get; set; }
    }

    internal sealed class PromptHistory
    {
        internal const int Capacity = 100;
        private readonly string path;

        private sealed class StoredHistory
        {
            public int Version { get; set; }
            public List<PromptHistoryEntry> Entries { get; set; }
        }

        internal PromptHistory() : this(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "VoicePromptAssistant", "history.dat")) { }

        internal PromptHistory(string path) { this.path = Path.GetFullPath(path); }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        }

        internal List<PromptHistoryEntry> Load()
        {
            byte[] encrypted;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new BinaryReader(file))
                    encrypted = reader.ReadBytes(checked((int)file.Length));
            }
            catch (FileNotFoundException) { return new List<PromptHistoryEntry>(); }
            catch (DirectoryNotFoundException) { return new List<PromptHistoryEntry>(); }

            var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            try
            {
                var saved = Serializer().Deserialize<StoredHistory>(Encoding.UTF8.GetString(plain));
                if (saved == null || saved.Version != 1 || saved.Entries == null ||
                    saved.Entries.Count > Capacity || saved.Entries.Exists(entry => entry == null ||
                        entry.Id == Guid.Empty || entry.SessionId == Guid.Empty || entry.SavedUtc == default(DateTime) ||
                        entry.Original == null || entry.Prompt == null))
                    throw new InvalidDataException("无法读取本机历史记录的格式。");
                return saved.Entries;
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        internal static bool Remember(List<PromptHistoryEntry> entries, Guid sessionId, string original, string prompt)
        {
            original = String.IsNullOrWhiteSpace(original) ? "" : original;
            prompt = String.IsNullOrWhiteSpace(prompt) ? "" : prompt;
            if (original.Length == 0 && prompt.Length == 0) return false;
            if (sessionId == Guid.Empty) throw new ArgumentException("历史记录缺少所属录音或草稿编号。", "sessionId");
            if (entries.Exists(entry => entry.SessionId == sessionId && entry.Original == original &&
                (prompt.Length == 0 || entry.Prompt == prompt))) return false;

            // Complete a transcript in place; keep earlier finished rewrites as separate versions.
            var version = entries.Find(entry => entry.SessionId == sessionId &&
                entry.Original == original && entry.Prompt.Length == 0);
            if (version == null) version = new PromptHistoryEntry { Id = Guid.NewGuid() };
            else entries.Remove(version);
            version.SessionId = sessionId;
            version.Original = original;
            version.Prompt = prompt;
            version.SavedUtc = DateTime.UtcNow;
            entries.Insert(0, version);
            if (entries.Count > Capacity) entries.RemoveAt(entries.Count - 1);
            return true;
        }

        internal List<PromptHistoryEntry> Save(Guid sessionId, string original, string prompt)
        {
            // The same Windows user can open the assistant in different desktop sessions.
            string mutexName;
            using (var user = WindowsIdentity.GetCurrent())
                mutexName = @"Global\VoicePromptAssistant.History." + user.User.Value;
            using (var mutex = new Mutex(false, mutexName))
            {
                try
                {
                    if (!mutex.WaitOne(TimeSpan.FromSeconds(2))) throw new IOException("历史记录暂时正由另一窗口保存。");
                }
                catch (AbandonedMutexException) { } // Acquired after another writer exited.
                try
                {
                    var entries = Load();
                    if (Remember(entries, sessionId, original, prompt)) Write(entries);
                    return entries;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private void Write(List<PromptHistoryEntry> entries)
        {
            var stored = new StoredHistory { Version = 1, Entries = entries };
            var plain = Encoding.UTF8.GetBytes(Serializer().Serialize(stored));
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain, 0, plain.Length); }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(encrypted, 0, encrypted.Length);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
