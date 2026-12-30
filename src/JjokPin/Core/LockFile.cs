using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace JjokPin.Core
{
    /// <summary>마스터 암호에서 만든 키. 같은 소금값을 쓰는 파일은 이 키 하나로 열린다.</summary>
    public sealed class MasterKey
    {
        public const int DefaultIterations = 600000;
        public const int MaxIterations = 10000000; // 망가진 파일이 끝없이 계산하게 만들지 못하게 한다

        public byte[] Salt { get; }
        public int Iterations { get; }
        internal byte[] Key { get; }

        internal MasterKey(byte[] salt, int iterations, byte[] key) { Salt = salt; Iterations = iterations; Key = key; }

        public static MasterKey Derive(string password, byte[] salt, int iterations)
        {
            // 한글 암호를 다른 자판에서 쳐도 같은 글자면 같은 키가 나오게 한다
            var bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
            try { return new MasterKey(salt, iterations, Pbkdf2.Sha256(bytes, salt, iterations, 32)); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }

        public static MasterKey Create(string password, int iterations) => Derive(password, LockFile.Random(16), iterations);
    }

    /// <summary>PBKDF2-SHA256. 윈도우 내장 기능(bcrypt.dll)을 쓰고, 없으면 .NET 의 것을 쓴다. 결과는 같다.</summary>
    public static class Pbkdf2
    {
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string implementation, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDeriveKeyPBKDF2(IntPtr algorithm, byte[] password, int passwordLength, byte[] salt, int saltLength,
            ulong iterations, byte[] result, int resultLength, int flags);

        public static byte[] Sha256(byte[] password, byte[] salt, int iterations, int length) =>
            Native(password, salt, iterations, length) ?? Managed(password, salt, iterations, length);

        public static byte[] Native(byte[] password, byte[] salt, int iterations, int length)
        {
            IntPtr algorithm;
            try { if (BCryptOpenAlgorithmProvider(out algorithm, "SHA256", null, 8 /* HMAC */) != 0) return null; }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException) { return null; }
            try
            {
                var result = new byte[length];
                return BCryptDeriveKeyPBKDF2(algorithm, password, password.Length, salt, salt.Length, (ulong)iterations, result, length, 0) == 0 ? result : null;
            }
            catch (EntryPointNotFoundException) { return null; }
            finally { BCryptCloseAlgorithmProvider(algorithm, 0); }
        }

        public static byte[] Managed(byte[] password, byte[] salt, int iterations, int length)
        {
            using (var derive = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256)) return derive.GetBytes(length);
        }
    }

    /// <summary>Unreadable: 파일을 읽지 못했다(다른 프로그램이 쓰는 중 등). 깨졌는지는 알 수 없다.</summary>
    public enum OpenResult { Ok, WrongPassword, Damaged, Unreadable }

    /// <summary>
    /// 암호화한 파일 하나. 여는 데 필요한 것이 모두 들어 있어 다른 파일이 없어져도 암호만 알면 열린다.
    /// <code>
    ///   0  표시 "JJOKLCK1"      8  종류        9  PBKDF2 횟수    13  소금값(16)
    ///  29  키 IV(16)           45  감싼 메모 키(48)            93  머리 확인값(32)
    /// 125  글 IV(16)          141  암호화한 글(AES-256-CBC)    끝  전체 확인값(HMAC-SHA256, 32)
    /// </code>
    /// 확인값을 먼저 맞춰 본 뒤에만 푼다.
    /// </summary>
    public static class LockFile
    {
        public const byte NoteKind = (byte)'N', SelectedKind = (byte)'S', AllKind = (byte)'A', JournalKind = (byte)'J';
        internal const int EnvelopeSize = 125;
        const int MinSize = EnvelopeSize + 16 + 16 + 32;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("JJOKLCK1");

        internal static byte[] Random(int size)
        {
            var bytes = new byte[size];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return bytes;
        }

        // 키 하나에서 암호화용과 확인용을 따로 만든다
        static byte[] Sub(byte[] key, string use)
        {
            using (var h = new HMACSHA256(key)) return h.ComputeHash(Encoding.ASCII.GetBytes("JjokPin " + use));
        }

        static byte[] Mac(byte[] key, byte[] data, int length)
        {
            using (var h = new HMACSHA256(Sub(key, "mac"))) return h.ComputeHash(data, 0, length);
        }

        static byte[] Crypt(byte[] key, byte[] iv, byte[] data, int start, int length, bool encrypt)
        {
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                using (var t = encrypt ? aes.CreateEncryptor(Sub(key, "enc"), iv) : aes.CreateDecryptor(Sub(key, "enc"), iv))
                    return t.TransformFinalBlock(data, start, length);
            }
        }

        // 틀린 자리에 따라 걸리는 시간이 달라지지 않게 끝까지 비교한다
        static bool Same(byte[] a, byte[] data, int start)
        {
            var diff = 0;
            for (var i = 0; i < a.Length; i++) diff |= a[i] ^ data[start + i];
            return diff == 0;
        }

        static byte[] Part(byte[] data, int start, int length)
        {
            var part = new byte[length];
            Buffer.BlockCopy(data, start, part, 0, length);
            return part;
        }

        /// <summary>메모 키를 마스터 키로 감싼 머리 부분.</summary>
        internal static byte[] Wrap(byte kind, MasterKey master, byte[] noteKey)
        {
            var iv = Random(16);
            var wrapped = Crypt(master.Key, iv, noteKey, 0, noteKey.Length, true);
            var head = new byte[EnvelopeSize];
            Buffer.BlockCopy(Magic, 0, head, 0, 8);
            head[8] = kind;
            for (var i = 0; i < 4; i++) head[9 + i] = (byte)(master.Iterations >> (8 * i));
            Buffer.BlockCopy(master.Salt, 0, head, 13, 16);
            Buffer.BlockCopy(iv, 0, head, 29, 16);
            Buffer.BlockCopy(wrapped, 0, head, 45, 48);
            Buffer.BlockCopy(Mac(master.Key, head, 93), 0, head, 93, 32);
            return head;
        }

        internal static byte[] Seal(byte[] envelope, byte[] noteKey, byte[] payload)
        {
            var iv = Random(16);
            var body = Crypt(noteKey, iv, payload, 0, payload.Length, true);
            var data = new byte[EnvelopeSize + 16 + body.Length + 32];
            Buffer.BlockCopy(envelope, 0, data, 0, EnvelopeSize);
            Buffer.BlockCopy(iv, 0, data, EnvelopeSize, 16);
            Buffer.BlockCopy(body, 0, data, EnvelopeSize + 16, body.Length);
            Buffer.BlockCopy(Mac(noteKey, data, data.Length - 32), 0, data, data.Length - 32, 32);
            return data;
        }

        internal static byte[] Seal(byte kind, MasterKey master, byte[] payload)
        {
            var key = Random(32);
            return Seal(Wrap(kind, master, key), key, payload);
        }

        /// <summary>암호 없이 읽을 수 있는 머리 정보. 쪽핀이 만든 모양이 아니면 false.</summary>
        internal static bool TryReadHead(byte[] data, out byte kind, out byte[] salt, out int iterations)
        {
            kind = 0; salt = null; iterations = 0;
            if (data.Length < MinSize || (data.Length - MinSize) % 16 != 0) return false;
            for (var i = 0; i < 8; i++) if (data[i] != Magic[i]) return false;
            kind = data[8];
            for (var i = 0; i < 4; i++) iterations |= data[9 + i] << (8 * i);
            salt = Part(data, 13, 16);
            return iterations >= 1 && iterations <= MasterKey.MaxIterations;
        }

        /// <summary>메모 키로 글을 푼다. 확인값이 맞지 않으면 풀지 않고 false.</summary>
        internal static bool OpenBody(byte[] data, byte[] noteKey, out byte[] payload)
        {
            payload = null;
            if (data.Length < MinSize || (data.Length - MinSize) % 16 != 0 || !Same(Mac(noteKey, data, data.Length - 32), data, data.Length - 32)) return false;
            payload = Crypt(noteKey, Part(data, EnvelopeSize, 16), data, EnvelopeSize + 16, data.Length - EnvelopeSize - 48, false);
            return true;
        }

        /// <summary>WrongPassword 는 머리 부분이 이 키로 확인되지 않는다는 뜻이고, Damaged 는 키는 맞는데 글이 깨졌다는 뜻이다.</summary>
        internal static OpenResult Open(byte[] data, MasterKey master, out byte[] envelope, out byte[] noteKey, out byte[] payload)
        {
            envelope = noteKey = payload = null;
            byte kind; byte[] salt; int iterations;
            if (!TryReadHead(data, out kind, out salt, out iterations)) return OpenResult.Damaged;
            if (!Same(Mac(master.Key, data, 93), data, 93)) return OpenResult.WrongPassword;
            var key = Crypt(master.Key, Part(data, 29, 16), data, 45, 48, false);
            if (!OpenBody(data, key, out payload)) return OpenResult.Damaged;
            envelope = Part(data, 0, EnvelopeSize);
            noteKey = key;
            return OpenResult.Ok;
        }
    }
}
