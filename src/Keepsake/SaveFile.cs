using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Keepsake
{
    /// <summary>What a save list shows without loading the save itself.</summary>
    public sealed class SaveInfo
    {
        /// <summary>Which game wrote it. A save from another game is refused.</summary>
        public string Game { get; set; } = "";
        public string GameVersion { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime SavedAt { get; set; } = DateTime.UtcNow;
        /// <summary>Anything else worth showing, e.g. "Year" = "12".</summary>
        public Dictionary<string, string> Details { get; } = new Dictionary<string, string>();
    }

    /// <summary>The save is damaged, from another game, or needs something this version no longer has.</summary>
    public sealed class SaveException : Exception
    {
        public SaveException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// The file around a save: a readable header, then the compressed contents with a checksum, so damage is noticed
    /// before anything is loaded.
    /// </summary>
    public static class SaveFile
    {
        private static readonly byte[] Magic = { (byte)'K', (byte)'E', (byte)'E', (byte)'P' };
        private const byte Format = 1;

        public static void Write(Stream to, SaveInfo info, Action<Stream> contents)
        {
            var body = new MemoryStream();
            using (var zip = new GZipStream(body, CompressionLevel.Fastest, leaveOpen: true)) contents(zip);

            var w = new BinaryWriter(to, new UTF8Encoding(false), leaveOpen: true);
            w.Write(Magic);
            w.Write(Format);
            w.Write(info.Game); w.Write(info.GameVersion); w.Write(info.Title);
            w.Write(info.SavedAt.ToUniversalTime().Ticks);
            w.Write(info.Details.Count);
            foreach (var kv in info.Details) { w.Write(kv.Key); w.Write(kv.Value); }
            w.Write(body.Length);
            w.Write(Crc32(body.GetBuffer(), (int)body.Length));
            w.Flush();
            body.WriteTo(to);
        }

        /// <summary>Reads only the header.</summary>
        public static SaveInfo ReadInfo(Stream from, string? game = null) => Guard(() => Header(Reader(from), game));

        /// <summary>Checks the whole save and hands its contents to <paramref name="contents"/>.</summary>
        public static SaveInfo Read(Stream from, Action<SaveInfo, Stream> contents, string? game = null)
        {
            byte[] body = Array.Empty<byte>();
            var info = Guard(() =>
            {
                var r = Reader(from);
                var header = Header(r, game);
                long length = r.ReadInt64();
                uint checksum = r.ReadUInt32();
                if (length < 0 || length > int.MaxValue || from.CanSeek && length > from.Length - from.Position) throw new SaveException("The save is cut short.");
                body = r.ReadBytes((int)length);
                if (body.Length != length) throw new SaveException("The save is cut short.");
                if (Crc32(body, body.Length) != checksum) throw new SaveException("The save is damaged.");
                return header;
            });
            var plain = new MemoryStream();
            using (var zip = new GZipStream(new MemoryStream(body), CompressionMode.Decompress)) zip.CopyTo(plain);
            plain.Position = 0;
            contents(info, plain);
            return info;
        }

        private static BinaryReader Reader(Stream s) => new BinaryReader(s, new UTF8Encoding(false), leaveOpen: true);

        private static SaveInfo Header(BinaryReader r, string? game)
        {
            var magic = r.ReadBytes(Magic.Length);
            if (magic.Length != Magic.Length || !magic.AsSpan().SequenceEqual(Magic)) throw new SaveException("This is not a save file.");
            byte format = r.ReadByte();
            if (format > Format) throw new SaveException("The save was made by a newer version.");
            var info = new SaveInfo { Game = r.ReadString(), GameVersion = r.ReadString(), Title = r.ReadString(), SavedAt = new DateTime(r.ReadInt64(), DateTimeKind.Utc) };
            for (int i = r.ReadInt32(); i > 0; i--) { string key = r.ReadString(); info.Details[key] = r.ReadString(); }
            if (game != null && info.Game != game) throw new SaveException($"This save belongs to {info.Game}, not {game}.");
            return info;
        }

        private static SaveInfo Guard(Func<SaveInfo> read)
        {
            try { return read(); }
            catch (Exception e) when (e is EndOfStreamException || e is ArgumentException || e is FormatException) { throw new SaveException("The save is damaged.", e); }
        }

        private static uint Crc32(byte[] data, int length)
        {
            uint crc = 0xFFFFFFFF;
            for (int i = 0; i < length; i++) crc = Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }

        private static readonly uint[] Table = MakeTable();

        private static uint[] MakeTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }
    }
}
