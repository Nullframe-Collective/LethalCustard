using System.IO.Compression;
using System.Text;

namespace LethalCustard;

internal static class LethalChunks
{
    internal const int ChunkChars = 600;
    private const char Marker = '~';

    internal static List<string> Pack(string json, int id, int chunkChars = ChunkChars)
    {
        if (Encoding.UTF8.GetByteCount(json) <= chunkChars)
        {
            return new List<string> { json };
        }

        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
        {
            byte[] raw = Encoding.UTF8.GetBytes(json);
            deflate.Write(raw, 0, raw.Length);
        }

        string packed = Convert.ToBase64String(output.ToArray());
        int count = (packed.Length + chunkChars - 1) / chunkChars;
        var parts = new List<string>(count);
        for (int index = 0; index < count; index++)
        {
            string piece = packed.Substring(index * chunkChars, Math.Min(chunkChars, packed.Length - index * chunkChars));
            parts.Add($"{Marker}{id}:{index}:{count}:{piece}");
        }

        return parts;
    }

    internal sealed class Assembler
    {
        private const int MaxPending = 8;
        private const int MaxParts = 512;
        private readonly Dictionary<int, string[]> _pending = new();
        private readonly Queue<int> _order = new();

        internal bool Add(string payload, out string json)
        {
            json = null;
            if (string.IsNullOrEmpty(payload))
            {
                return false;
            }

            if (payload[0] != Marker)
            {
                json = payload;
                return true;
            }

            string[] fields = payload.Substring(1).Split(':', 4);
            if (fields.Length != 4 || !int.TryParse(fields[0], out int id) || !int.TryParse(fields[1], out int index) ||
                !int.TryParse(fields[2], out int count) || count < 1 || count > MaxParts || index < 0 || index >= count)
            {
                return false;
            }

            if (!_pending.TryGetValue(id, out string[] parts) || parts.Length != count)
            {
                parts = new string[count];
                _pending[id] = parts;
                _order.Enqueue(id);
                while (_order.Count > MaxPending)
                {
                    _pending.Remove(_order.Dequeue());
                }
            }

            parts[index] = fields[3];
            if (parts.Any(part => part == null))
            {
                return false;
            }

            _pending.Remove(id);
            try
            {
                byte[] packed = Convert.FromBase64String(string.Concat(parts));
                using var input = new MemoryStream(packed);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(deflate, Encoding.UTF8);
                json = reader.ReadToEnd();
                return json.Length <= 1 << 20;
            }
            catch (Exception exception) when (exception is FormatException or InvalidDataException or IOException)
            {
                json = null;
                return false;
            }
        }
    }
}
