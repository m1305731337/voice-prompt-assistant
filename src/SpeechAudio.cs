using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace VoicePrompt
{
    internal static class SpeechAudio
    {
        private const int Rate = 16000;
        private const int BytesPerSecond = Rate * 2;

        // SenseVoice is a short-utterance model. Split longer recordings at a local quiet point.
        public static IEnumerable<string> Segments(string wavPath, string directory, CancellationToken token)
        {
            using (var input = new BinaryReader(File.OpenRead(wavPath), Encoding.ASCII))
            {
                long length = FindAudio(input);
                int index = 0;
                while (length > 0)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] buffer = input.ReadBytes((int)Math.Min(length, 28 * BytesPerSecond));
                    if (buffer.Length == 0) throw new EndOfStreamException("录音文件不完整。");
                    int take = (length <= buffer.Length) ? buffer.Length : FindPause(buffer);
                    input.BaseStream.Seek(take - buffer.Length, SeekOrigin.Current);
                    length -= take;
                    // No samples at all above the PCM quantisation floor.
                    bool silent = true;
                    for (int i = 0; i < take; i += 2)
                    {
                        if (Math.Abs((int)BitConverter.ToInt16(buffer, i)) > 2) { silent = false; break; }
                    }
                    if (silent) continue;
                    string name = (++index).ToString("D5", CultureInfo.InvariantCulture) + ".wav";
                    using (var output = new BinaryWriter(File.Create(Path.Combine(directory, name))))
                    {
                        output.Write(Encoding.ASCII.GetBytes("RIFF"));
                        output.Write(36 + take);
                        output.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                        output.Write(16);
                        output.Write((short)1);
                        output.Write((short)1);
                        output.Write(Rate);
                        output.Write(BytesPerSecond);
                        output.Write((short)2);
                        output.Write((short)16);
                        output.Write(Encoding.ASCII.GetBytes("data"));
                        output.Write(take);
                        output.Write(buffer, 0, take);
                    }
                    yield return name;
                }
            }
        }

        private static long FindAudio(BinaryReader reader)
        {
            if (ChunkId(reader) != "RIFF") throw new InvalidDataException("录音文件不是标准 WAV 格式。");
            reader.ReadUInt32();
            if (ChunkId(reader) != "WAVE") throw new InvalidDataException("无法读取录音文件头。");
            Stream stream = reader.BaseStream;
            bool hasFormat = false;
            while (stream.Position + 8 <= stream.Length)
            {
                string type = ChunkId(reader);
                long length = reader.ReadUInt32();
                long start = stream.Position;
                if (length > stream.Length - start) throw new InvalidDataException("录音文件不完整。");
                if (type == "fmt ")
                {
                    if (length < 16 || reader.ReadUInt16() != 1 || reader.ReadUInt16() != 1 || reader.ReadInt32() != Rate)
                        throw Unsupported();
                    reader.ReadInt32();
                    if (reader.ReadUInt16() != 2 || reader.ReadUInt16() != 16) throw Unsupported();
                    hasFormat = true;
                }
                if (type == "data" && hasFormat)
                {
                    if ((length & 1) != 0) throw new InvalidDataException("录音文件有残缺的采样。");
                    return length;
                }
                stream.Position = start + length + (length & 1);
            }
            throw new InvalidDataException("录音文件缺少音频数据。");
        }

        private static string ChunkId(BinaryReader reader)
        {
            return Encoding.ASCII.GetString(reader.ReadBytes(4));
        }

        private static Exception Unsupported()
        {
            return new InvalidDataException("本地转写需要 16 kHz、16 位单声道 PCM 录音。");
        }

        private static int FindPause(byte[] pcm)
        {
            const int window = BytesPerSecond / 10;
            int bestStart = 20 * BytesPerSecond;
            long lowest = Int64.MaxValue;
            for (int start = bestStart; start + window <= pcm.Length; start += window)
            {
                long energy = 0;
                for (int sample = start; sample < start + window; sample += 2)
                    energy += Math.Abs((int)BitConverter.ToInt16(pcm, sample));
                if (energy > lowest) continue;
                lowest = energy;
                bestStart = start;
            }
            return bestStart + window / 2;
        }
    }
}
