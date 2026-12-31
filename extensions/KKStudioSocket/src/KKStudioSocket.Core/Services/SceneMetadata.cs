using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KKStudioSocket.Commands;

namespace KKStudioSocket.Services
{
    // Read only top-level keys. Never execute scene hooks or deserialize arbitrary plugin values.
    internal sealed class SceneMetadata
    {
        private static readonly byte[] Marker = Encoding.UTF8.GetBytes("\r【KStudio】\u0004KKEx");
        private readonly byte[] bytes;
        private int cursor;
        private int budget = 1000000;

        private SceneMetadata(byte[] bytes) { this.bytes = bytes; }

        private static CommandException Unsupported() => new CommandException("CAPABILITY_UNAVAILABLE",
            "Cannot reliably read a Studio KKEx v3 scene dictionary in the last 32 MiB of this PNG.");

        internal static string[] Keys(Stream stream)
        {
            var reader = new BinaryReader(stream);
            if (!reader.ReadBytes(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw Unsupported();
            stream.Position = Math.Max(8, stream.Length - 32 * 1024 * 1024);
            var tail = reader.ReadBytes((int)(stream.Length - stream.Position));
            for (int i = tail.Length - Marker.Length - 9; i >= 0; --i)
            {
                if (tail[i] != Marker[0]) continue;
                int j = 1;
                while (j < Marker.Length && tail[i + j] == Marker[j]) ++j;
                if (j != Marker.Length) continue;
                int p = i + j;
                if (BitConverter.ToInt32(tail, p) != 3 || BitConverter.ToInt32(tail, p + 4) != tail.Length - p - 8)
                    continue;
                try { return new SceneMetadata(tail) { cursor = p + 8 }.ReadKeys(); }
                catch (DecoderFallbackException) { throw Unsupported(); }
            }
            throw Unsupported();
        }

        private int Take(int n)
        {
            if (n < 0 || n > bytes.Length - cursor) throw Unsupported();
            cursor += n;
            return cursor - n;
        }

        private int Byte() => bytes[Take(1)];

        private int Number(int size)
        {
            long value = 0;
            while (size-- > 0) value = value * 256 + Byte();
            if (value > bytes.Length) throw Unsupported();
            return (int)value;
        }

        private string[] ReadKeys()
        {
            int tag = Byte();
            int size = tag >= 128 && tag < 144 ? tag - 128 : tag == 222 ? Number(2) : tag == 223 ? Number(4) : -1;
            if (size < 0 || size > 4096) throw Unsupported();
            var keys = new HashSet<string>();
            var utf8 = new UTF8Encoding(false, true);
            for (int i = 0; i < size; ++i)
            {
                tag = Byte();
                int length = tag >= 160 && tag < 192 ? tag - 160 :
                    tag >= 217 && tag <= 219 ? Number(1 << (tag - 217)) : -1;
                if (length < 1 || length > 512 || !keys.Add(utf8.GetString(bytes, Take(length), length))) throw Unsupported();
                Skip(0);
            }
            if (cursor != bytes.Length) throw Unsupported();
            return keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        }

        // MessagePack scalar, blob and container lengths. Bound recursion and work on malformed input.
        private void Skip(int depth)
        {
            if (depth > 64 || --budget < 0) throw Unsupported();
            int tag = Byte(), children;
            if (tag < 0x80 || tag >= 0xe0 || tag == 0xc0 || tag == 0xc2 || tag == 0xc3) return;
            if (tag < 0x90) children = 2 * (tag - 0x80);
            else if (tag < 0xa0) children = tag - 0x90;
            else if (tag < 0xc0) { Take(tag - 0xa0); return; }
            else if (tag == 0xc1) throw Unsupported();
            else if (tag <= 0xc9) { Take(Number(1 << ((tag - 0xc4) % 3)) + (tag >= 0xc7 ? 1 : 0)); return; }
            else if (tag <= 0xcb) { Take(tag == 0xca ? 4 : 8); return; }
            else if (tag <= 0xd3) { Take(1 << ((tag - 0xcc) % 4)); return; }
            else if (tag <= 0xd8) { Take(1 + (1 << (tag - 0xd4))); return; }
            else if (tag <= 0xdb) { Take(Number(1 << (tag - 0xd9))); return; }
            else children = Number(tag % 2 == 0 ? 2 : 4) * (tag >= 0xde ? 2 : 1);
            while (children-- > 0) Skip(depth + 1);
        }
    }
}
