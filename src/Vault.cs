using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace IRacingBackup
{
    /// <summary>Das Backup ist verschlüsselt, und es fehlt das richtige Passwort.</summary>
    public sealed class PasswordException : UserException
    {
        public PasswordException(string message) : base(message) { }
    }

    /// <summary>
    /// Verschlüsselte Backups (.irbackup): eine ZIP-Datei in Blöcken zu 64 KB. Das Format ist in docs/encryption.md beschrieben.
    /// Jeder Block ist mit AES-256 verschlüsselt und mit HMAC-SHA256 gesichert. Position und Ende sind Teil der Prüfsumme,
    /// deshalb fallen auch vertauschte, fehlende oder abgeschnittene Blöcke auf.
    /// </summary>
    public static class Vault
    {
        public const string Extension = ".irbackup";
        public const int MinPasswordLength = 8;
        internal const int ChunkSize = 65536;
        internal const int PrefixSize = 9, IvSize = 16, MacSize = 32, SaltSize = 16;
        internal const int RecordSize = IvSize + ChunkSize + 16 + MacSize;
        internal const int HeaderSize = 8 + 1 + 4 + SaltSize + MacSize;
        /// <summary>Bremst das Durchprobieren von Passwörtern. Steht im Dateikopf und darf später steigen.</summary>
        private const int Iterations = 600000;
        private const int MaxIterations = 20000000;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("iRbackup");

        internal sealed class Keys
        {
            public byte[] Encryption;
            public byte[] Mac;
        }

        public static bool IsEncrypted(Stream stream)
        {
            var start = new byte[Magic.Length];
            int read = ReadFully(stream, start, 0, start.Length);
            stream.Position = 0;
            return read == start.Length && Same(start, 0, Magic);
        }

        private static Keys Derive(string password, byte[] salt, int iterations)
        {
            byte[] secret = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
            using (var kdf = new Rfc2898DeriveBytes(secret, salt, iterations, HashAlgorithmName.SHA256))
            using (var hmac = new HMACSHA256(kdf.GetBytes(32)))
                return new Keys
                {
                    Encryption = hmac.ComputeHash(Encoding.ASCII.GetBytes("iRbackup encryption")),
                    Mac = hmac.ComputeHash(Encoding.ASCII.GetBytes("iRbackup authentication"))
                };
        }

        internal static Keys WriteHeader(Stream target, string password)
        {
            var salt = new byte[SaltSize];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
            Keys keys = Derive(password, salt, Iterations);
            var header = new byte[HeaderSize];
            Magic.CopyTo(header, 0);
            header[8] = 1;
            BitConverter.GetBytes(Iterations).CopyTo(header, 9);
            salt.CopyTo(header, 13);
            HeaderMac(keys, header).CopyTo(header, HeaderSize - MacSize);
            target.Write(header, 0, header.Length);
            return keys;
        }

        internal static Keys ReadHeader(Stream source, string password)
        {
            var header = new byte[HeaderSize];
            if (ReadFully(source, header, 0, HeaderSize) != HeaderSize || !Same(header, 0, Magic)) throw Damaged();
            if (header[8] != 1)
                throw new UserException(L.T("Dieses Backup stammt von einer neueren Version von {0}. Bitte die neuste EXE verwenden.",
                    "This backup was made with a newer version of {0}. Please use the latest EXE.", AppInfo.Name));
            int iterations = BitConverter.ToInt32(header, 9);
            if (iterations < 1 || iterations > MaxIterations) throw Damaged();
            if (password == null) throw new PasswordException(L.T("Dieses Backup ist verschlüsselt.", "This backup is encrypted."));
            var salt = new byte[SaltSize];
            Array.Copy(header, 13, salt, 0, SaltSize);
            Keys keys = Derive(password, salt, iterations);
            if (!Same(header, HeaderSize - MacSize, HeaderMac(keys, header)))
                throw new PasswordException(L.T("Das Passwort ist falsch.", "The password is wrong."));
            return keys;
        }

        private static byte[] HeaderMac(Keys keys, byte[] header)
        {
            var signed = new byte[PrefixSize + HeaderSize - MacSize];
            Prefix(signed, -1, false);
            Array.Copy(header, 0, signed, PrefixSize, HeaderSize - MacSize);
            using (var hmac = new HMACSHA256(keys.Mac)) return hmac.ComputeHash(signed);
        }

        /// <summary>Position und «letzter Block» fliessen in die Prüfsumme ein, stehen aber nicht in der Datei.</summary>
        internal static void Prefix(byte[] buffer, long index, bool last)
        {
            BitConverter.GetBytes(index).CopyTo(buffer, 0);
            buffer[8] = (byte)(last ? 1 : 0);
        }

        internal static InvalidDataException Damaged()
        {
            return new InvalidDataException(L.T("Das verschlüsselte Backup ist beschädigt oder unvollständig.", "The encrypted backup is damaged or incomplete."));
        }

        /// <summary>Vergleicht immer alle Bytes, damit die Dauer nichts verrät.</summary>
        internal static bool Same(byte[] buffer, int offset, byte[] expected)
        {
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= buffer[offset + i] ^ expected[i];
            return difference == 0;
        }

        internal static int ReadFully(Stream source, byte[] buffer, int offset, int count)
        {
            int total = 0, read;
            while (total < count && (read = source.Read(buffer, offset + total, count - total)) > 0) total += read;
            return total;
        }
    }

    /// <summary>Verschlüsselt beim Schreiben. Erst Finish macht die Datei gültig; der darunterliegende Datenstrom bleibt offen.</summary>
    public sealed class EncryptingStream : Stream
    {
        private readonly Stream _target;
        private readonly Vault.Keys _keys;
        private readonly HMACSHA256 _hmac;
        private readonly AesCryptoServiceProvider _aes = new AesCryptoServiceProvider { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 };
        private readonly RandomNumberGenerator _random = RandomNumberGenerator.Create();
        private readonly byte[] _chunk = new byte[Vault.ChunkSize];
        private readonly byte[] _record = new byte[Vault.PrefixSize + Vault.RecordSize];
        private int _used;
        private long _index, _written;

        public EncryptingStream(Stream target, string password)
        {
            _target = target;
            _keys = Vault.WriteHeader(target, password);
            _hmac = new HMACSHA256(_keys.Mac);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _written += count;
            while (count > 0)
            {
                // Ein voller Block wartet, bis feststeht, dass er nicht der letzte ist.
                if (_used == _chunk.Length) WriteRecord(false);
                int part = Math.Min(count, _chunk.Length - _used);
                Buffer.BlockCopy(buffer, offset, _chunk, _used, part);
                _used += part;
                offset += part;
                count -= part;
            }
        }

        public void Finish() { WriteRecord(true); }

        private void WriteRecord(bool last)
        {
            var iv = new byte[Vault.IvSize];
            _random.GetBytes(iv);
            byte[] cipher;
            using (ICryptoTransform encryptor = _aes.CreateEncryptor(_keys.Encryption, iv)) cipher = encryptor.TransformFinalBlock(_chunk, 0, _used);
            Vault.Prefix(_record, _index, last);
            iv.CopyTo(_record, Vault.PrefixSize);
            cipher.CopyTo(_record, Vault.PrefixSize + Vault.IvSize);
            int length = Vault.IvSize + cipher.Length;
            byte[] mac = _hmac.ComputeHash(_record, 0, Vault.PrefixSize + length);
            _target.Write(_record, Vault.PrefixSize, length);
            _target.Write(mac, 0, mac.Length);
            _index++;
            _used = 0;
        }

        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return _written; } }
        public override long Position { get { return _written; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _aes.Dispose(); _hmac.Dispose(); _random.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Entschlüsselt beim Lesen, auch mitten in der Datei. Nichts verlässt den Datenstrom ungeprüft.</summary>
    public sealed class DecryptingStream : Stream
    {
        private readonly Stream _source;
        private readonly Vault.Keys _keys;
        private readonly HMACSHA256 _hmac;
        private readonly AesCryptoServiceProvider _aes = new AesCryptoServiceProvider { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 };
        private readonly byte[] _record = new byte[Vault.PrefixSize + Vault.RecordSize];
        private readonly long _count, _length;
        private readonly int _lastSize;
        private long _position, _loaded = -1;
        private byte[] _chunk;

        public DecryptingStream(Stream source, string password)
        {
            _source = source;
            source.Position = 0;
            _keys = Vault.ReadHeader(source, password);
            _hmac = new HMACSHA256(_keys.Mac);
            long body = source.Length - Vault.HeaderSize;
            _count = (body + Vault.RecordSize - 1) / Vault.RecordSize;
            if (_count < 1) throw Vault.Damaged();
            _lastSize = (int)(body - (_count - 1) * Vault.RecordSize);
            Load(_count - 1);
            _length = (_count - 1) * Vault.ChunkSize + _chunk.Length;
        }

        private void Load(long index)
        {
            if (index == _loaded) return;
            bool last = index == _count - 1;
            int size = last ? _lastSize : Vault.RecordSize, content = size - Vault.IvSize - Vault.MacSize;
            if (content < 16 || content % 16 != 0) throw Vault.Damaged();
            _source.Position = Vault.HeaderSize + index * Vault.RecordSize;
            Vault.Prefix(_record, index, last);
            if (Vault.ReadFully(_source, _record, Vault.PrefixSize, size) != size) throw Vault.Damaged();
            byte[] mac = _hmac.ComputeHash(_record, 0, Vault.PrefixSize + size - Vault.MacSize);
            if (!Vault.Same(_record, Vault.PrefixSize + size - Vault.MacSize, mac)) throw Vault.Damaged();
            var iv = new byte[Vault.IvSize];
            Array.Copy(_record, Vault.PrefixSize, iv, 0, iv.Length);
            using (ICryptoTransform decryptor = _aes.CreateDecryptor(_keys.Encryption, iv))
                _chunk = decryptor.TransformFinalBlock(_record, Vault.PrefixSize + Vault.IvSize, content);
            if (!last && _chunk.Length != Vault.ChunkSize) throw Vault.Damaged();
            _loaded = index;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _length || count == 0) return 0;
            Load(_position / Vault.ChunkSize);
            int start = (int)(_position % Vault.ChunkSize), part = Math.Min(count, _chunk.Length - start);
            Buffer.BlockCopy(_chunk, start, buffer, offset, part);
            _position += part;
            return part;
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _length; } }
        public override long Position
        {
            get { return _position; }
            set { if (value < 0) throw new IOException("Position < 0"); _position = value; }
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            return Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? _position : _length);
        }
        public override void Flush() { }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _aes.Dispose(); _hmac.Dispose(); _source.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
