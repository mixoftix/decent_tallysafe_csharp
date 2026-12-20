using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Numerics;
using System.Security.Cryptography;

namespace decent_tallysafe_csharp
{
    public static partial class TallySafeCrypto
    {
        // =====================================================================
        // --- 1. HEX & BYTE ARRAY UTILITIES ---
        // =====================================================================

        public static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Array.Empty<byte>();
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex[2..];
            if ((hex.Length & 1) != 0) hex = "0" + hex;

            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return bytes;
        }

        public static string BytesToHex(ReadOnlySpan<byte> bytes, bool prefix0x = false)
        {
            char[] c = new char[bytes.Length * 2 + (prefix0x ? 2 : 0)];
            int offset = 0;
            if (prefix0x) { c[0] = '0'; c[1] = 'x'; offset = 2; }

            const string hexChars = "0123456789abcdef";
            for (int i = 0; i < bytes.Length; i++)
            {
                c[offset + i * 2] = hexChars[bytes[i] >> 4];
                c[offset + i * 2 + 1] = hexChars[bytes[i] & 0x0F];
            }
            return new string(c);
        }

        public static byte[] Sha256(ReadOnlySpan<byte> data)
        {
            return SHA256.HashData(data);
        }

        public static byte[] DoubleSha256(ReadOnlySpan<byte> data)
        {
            return SHA256.HashData(SHA256.HashData(data));
        }

        // =====================================================================
        // --- 2. PURE KECCAK-256 (ETHEREUM 0x01 DOMAIN PADDING) ---
        // =====================================================================

        private static readonly ulong[] KeccakRoundConstants =
        {
            0x0000000000000001UL, 0x0000000000008082UL, 0x800000000000808aUL,
            0x8000000080008000UL, 0x000000000000808bUL, 0x0000000080000001UL,
            0x8000000080008081UL, 0x8000000000008009UL, 0x000000000000008aUL,
            0x0000000000000088UL, 0x0000000080008009UL, 0x000000008000000aUL,
            0x000000008000808bUL, 0x800000000000008bUL, 0x8000000000008089UL,
            0x8000000000008003UL, 0x8000000000008002UL, 0x8000000000000080UL,
            0x000000000000800aUL, 0x800000008000000aUL, 0x8000000080008081UL,
            0x8000000000008080UL, 0x0000000080000001UL, 0x8000000080008008UL
        };

        private static readonly int[] KeccakRotOffsets =
        {
            1,  3,  6,  10, 15, 21, 28, 36, 45, 55, 2,  14,
            27, 41, 56, 8,  25, 43, 62, 18, 39, 61, 20, 44
        };

        private static readonly int[] KeccakPiLanes =
        {
            10, 7,  11, 17, 18, 3,  5,  16, 8,  21, 24, 4,
            15, 23, 19, 13, 12, 2,  20, 14, 22, 9,  6,  1
        };

        public static byte[] Keccak256(ReadOnlySpan<byte> input)
        {
            const int rateBytes = 136; // 1088 bits
            ulong[] state = new ulong[25];
            byte[] block = new byte[rateBytes];

            int offset = 0;
            while (input.Length - offset >= rateBytes)
            {
                AbsorbKeccakBlock(state, input.Slice(offset, rateBytes));
                offset += rateBytes;
            }

            int rem = input.Length - offset;
            if (rem > 0) input.Slice(offset, rem).CopyTo(block);
            block[rem] = 0x01;
            block[rateBytes - 1] |= 0x80;
            AbsorbKeccakBlock(state, block);

            byte[] output = new byte[32];
            for (int i = 0; i < 4; i++)
            {
                ulong lane = state[i];
                for (int b = 0; b < 8; b++)
                {
                    output[i * 8 + b] = (byte)((lane >> (b * 8)) & 0xFFUL);
                }
            }
            return output;
        }

        private static void AbsorbKeccakBlock(ulong[] st, ReadOnlySpan<byte> block)
        {
            for (int i = 0; i < 17; i++)
            {
                ulong lane = 0;
                for (int b = 0; b < 8; b++)
                {
                    lane |= ((ulong)block[i * 8 + b]) << (b * 8);
                }
                st[i] ^= lane;
            }

            ulong[] bc = new ulong[5];
            for (int round = 0; round < 24; round++)
            {
                for (int i = 0; i < 5; i++)
                    bc[i] = st[i] ^ st[i + 5] ^ st[i + 10] ^ st[i + 15] ^ st[i + 20];

                for (int i = 0; i < 5; i++)
                {
                    ulong t = bc[(i + 4) % 5] ^ BitOperations.RotateLeft(bc[(i + 1) % 5], 1);
                    for (int j = 0; j < 25; j += 5) st[j + i] ^= t;
                }

                ulong current = st[1];
                for (int i = 0; i < 24; i++)
                {
                    int j = KeccakPiLanes[i];
                    ulong next = st[j];
                    st[j] = BitOperations.RotateLeft(current, KeccakRotOffsets[i]);
                    current = next;
                }

                for (int j = 0; j < 25; j += 5)
                {
                    for (int i = 0; i < 5; i++) bc[i] = st[j + i];
                    for (int i = 0; i < 5; i++) st[j + i] ^= (~bc[(i + 1) % 5]) & bc[(i + 2) % 5];
                }

                st[0] ^= KeccakRoundConstants[round];
            }
        }


        // =====================================================================
        // --- 3. PURE SECP256K1 CURVE ARITHMETIC & EC-RECOVER ---
        // =====================================================================

        private static readonly BigInteger K1_P = BigInteger.Parse("0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEFFFFFC2F", System.Globalization.NumberStyles.HexNumber);
        private static readonly BigInteger K1_N = BigInteger.Parse("0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEBAAEDCE6AF48A03BBFD25E8CD0364141", System.Globalization.NumberStyles.HexNumber);
        private static readonly BigInteger K1_Gx = BigInteger.Parse("079BE667EF9DCBBAC55A06295CE870B07029BFCDB2DCE28D959F2815B16F81798", System.Globalization.NumberStyles.HexNumber);
        private static readonly BigInteger K1_Gy = BigInteger.Parse("0483ADA7726A3C4655DA4FBFC0E1108A8FD17B448A68554199C47D08FFB10D4B8", System.Globalization.NumberStyles.HexNumber);

        public readonly record struct EcPoint(BigInteger X, BigInteger Y, bool IsInfinity)
        {
            public static readonly EcPoint Infinity = new(0, 0, true);
        }

        private static BigInteger Mod(BigInteger a, BigInteger m)
        {
            BigInteger r = a % m;
            return r < 0 ? r + m : r;
        }

        private static BigInteger ModInverse(BigInteger a, BigInteger m)
        {
            return BigInteger.ModPow(Mod(a, m), m - 2, m);
        }

        public static EcPoint K1_PointAdd(EcPoint p1, EcPoint p2)
        {
            if (p1.IsInfinity) return p2;
            if (p2.IsInfinity) return p1;

            if (p1.X == p2.X)
            {
                if (Mod(p1.Y + p2.Y, K1_P) == 0) return EcPoint.Infinity;
                BigInteger lam = Mod(3 * p1.X * p1.X * ModInverse(2 * p1.Y, K1_P), K1_P);
                BigInteger x3 = Mod(lam * lam - 2 * p1.X, K1_P);
                BigInteger y3 = Mod(lam * (p1.X - x3) - p1.Y, K1_P);
                return new EcPoint(x3, y3, false);
            }
            else
            {
                BigInteger lam = Mod((p2.Y - p1.Y) * ModInverse(p2.X - p1.X, K1_P), K1_P);
                BigInteger x3 = Mod(lam * lam - p1.X - p2.X, K1_P);
                BigInteger y3 = Mod(lam * (p1.X - x3) - p1.Y, K1_P);
                return new EcPoint(x3, y3, false);
            }
        }

        public static EcPoint K1_ScalarMul(BigInteger k, EcPoint p)
        {
            EcPoint result = EcPoint.Infinity;
            EcPoint addend = p;
            k = Mod(k, K1_N);

            while (k > 0)
            {
                if (!k.IsEven) result = K1_PointAdd(result, addend);
                addend = K1_PointAdd(addend, addend);
                k >>= 1;
            }
            return result;
        }

        public static EcPoint K1_DecompressPubKey(ReadOnlySpan<byte> compPub33)
        {
            if (compPub33.Length != 33 || (compPub33[0] != 0x02 && compPub33[0] != 0x03))
                throw new ArgumentException("Invalid 33-byte SEC1 compressed public key.");

            BigInteger x = new(compPub33.Slice(1, 32), isUnsigned: true, isBigEndian: true);
            BigInteger ySq = Mod(BigInteger.ModPow(x, 3, K1_P) + 7, K1_P);
            BigInteger y = BigInteger.ModPow(ySq, (K1_P + 1) / 4, K1_P); // p ≡ 3 (mod 4)

            bool wantOdd = compPub33[0] == 0x03;
            if (y.IsEven == wantOdd) y = K1_P - y;

            return new EcPoint(x, y, false);
        }

        public static byte[] BigIntTo32BytesBE(BigInteger v)
        {
            byte[] raw = v.ToByteArray(isUnsigned: true, isBigEndian: true);
            if (raw.Length == 32) return raw;
            byte[] padded = new byte[32];
            if (raw.Length < 32)
                Buffer.BlockCopy(raw, 0, padded, 32 - raw.Length, raw.Length);
            else
                Buffer.BlockCopy(raw, raw.Length - 32, padded, 0, 32);
            return padded;
        }

        public static string K1_DeriveEthereumAddress(ReadOnlySpan<byte> compPub33)
        {
            EcPoint pt = K1_DecompressPubKey(compPub33);
            byte[] xy = new byte[64];
            BigIntTo32BytesBE(pt.X).CopyTo(xy, 0);
            BigIntTo32BytesBE(pt.Y).CopyTo(xy, 32);

            byte[] hash = Keccak256(xy);
            return BytesToHex(hash.AsSpan(12, 20), prefix0x: true);
        }

        // Recovers public key point Q from (msgHash32, r32, s32, yParity v in {0,1})
        public static EcPoint K1_EcRecover(ReadOnlySpan<byte> msgHash32, ReadOnlySpan<byte> r32, ReadOnlySpan<byte> s32, int yParity)
        {
            BigInteger r = new(r32, isUnsigned: true, isBigEndian: true);
            BigInteger s = new(s32, isUnsigned: true, isBigEndian: true);
            BigInteger e = new(msgHash32, isUnsigned: true, isBigEndian: true);

            if (r <= 0 || r >= K1_N || s <= 0 || s >= K1_N || (yParity != 0 && yParity != 1))
                return EcPoint.Infinity;

            byte[] compR = new byte[33];
            compR[0] = (byte)(yParity == 0 ? 0x02 : 0x03);
            BigIntTo32BytesBE(r).CopyTo(compR, 1);

            EcPoint R = K1_DecompressPubKey(compR);
            BigInteger rInv = ModInverse(r, K1_N);
            BigInteger u1 = Mod(-e * rInv, K1_N);
            BigInteger u2 = Mod(s * rInv, K1_N);

            EcPoint G = new(K1_Gx, K1_Gy, false);
            return K1_PointAdd(K1_ScalarMul(u1, G), K1_ScalarMul(u2, R));
        }

        public static bool K1_VerifyRaw(ReadOnlySpan<byte> compPub33, ReadOnlySpan<byte> msgHash32, ReadOnlySpan<byte> sig64)
        {
            EcPoint Q = K1_DecompressPubKey(compPub33);
            BigInteger r = new(sig64.Slice(0, 32), isUnsigned: true, isBigEndian: true);
            BigInteger s = new(sig64.Slice(32, 32), isUnsigned: true, isBigEndian: true);
            BigInteger e = new(msgHash32, isUnsigned: true, isBigEndian: true);

            if (r <= 0 || r >= K1_N || s <= 0 || s >= K1_N) return false;

            BigInteger w = ModInverse(s, K1_N);
            BigInteger u1 = Mod(e * w, K1_N);
            BigInteger u2 = Mod(r * w, K1_N);

            EcPoint G = new(K1_Gx, K1_Gy, false);
            EcPoint R = K1_PointAdd(K1_ScalarMul(u1, G), K1_ScalarMul(u2, Q));
            return !R.IsInfinity && Mod(R.X, K1_N) == r;
        }

        // =====================================================================
        // --- 4. NATIVE SECP256R1 (NIST P-256) VERIFIER ---
        // =====================================================================

        public static bool R1_VerifyRaw(ReadOnlySpan<byte> compPub33, ReadOnlySpan<byte> msgHash32, ReadOnlySpan<byte> sig64)
        {
            if (compPub33.Length != 33 || msgHash32.Length != 32 || sig64.Length != 64) return false;

            // Decompress NIST P-256 point: y^2 = x^3 - 3x + b (mod p)
            BigInteger p = BigInteger.Parse("0FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF", System.Globalization.NumberStyles.HexNumber);
            BigInteger b = BigInteger.Parse("05AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B", System.Globalization.NumberStyles.HexNumber);

            BigInteger x = new(compPub33.Slice(1, 32), isUnsigned: true, isBigEndian: true);
            BigInteger ySq = Mod(BigInteger.ModPow(x, 3, p) - 3 * x + b, p);
            BigInteger y = BigInteger.ModPow(ySq, (p + 1) / 4, p);

            bool wantOdd = compPub33[0] == 0x03;
            if (y.IsEven == wantOdd) y = p - y;

            ECParameters ecParams = new()
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint
                {
                    X = BigIntTo32BytesBE(x),
                    Y = BigIntTo32BytesBE(y)
                }
            };

            using ECDsa ecdsa = ECDsa.Create(ecParams);
            return ecdsa.VerifyHash(msgHash32, sig64, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        // =====================================================================
        // --- 5. PURE RIPEMD-160 & HASH160 ---
        // =====================================================================

        public static byte[] Hash160(ReadOnlySpan<byte> data)
        {
            return Ripemd160(Sha256(data));
        }

        public static byte[] Ripemd160(ReadOnlySpan<byte> msg)
        {
            ReadOnlySpan<int> r1 = new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 7, 4, 13, 1, 10, 6, 15, 3, 12, 0, 9, 5, 2, 14, 11, 8, 3, 10, 14, 4, 9, 15, 8, 1, 2, 7, 0, 6, 13, 11, 5, 12, 1, 9, 11, 10, 0, 8, 12, 4, 13, 3, 7, 15, 14, 5, 6, 2, 4, 0, 5, 9, 7, 12, 2, 10, 14, 1, 3, 8, 11, 6, 15, 13 };
            ReadOnlySpan<int> r2 = new int[] { 5, 14, 7, 0, 9, 2, 11, 4, 13, 6, 15, 8, 1, 10, 3, 12, 6, 11, 3, 7, 0, 13, 5, 10, 14, 15, 8, 12, 4, 9, 1, 2, 15, 5, 1, 3, 7, 14, 6, 9, 11, 8, 12, 2, 10, 0, 4, 13, 8, 6, 4, 1, 3, 11, 15, 0, 5, 12, 2, 13, 9, 7, 10, 14, 12, 15, 10, 4, 1, 5, 8, 7, 6, 2, 13, 14, 0, 3, 9, 11 };
            ReadOnlySpan<int> s1 = new int[] { 11, 14, 15, 12, 5, 8, 7, 9, 11, 13, 14, 15, 6, 7, 9, 8, 7, 6, 8, 13, 11, 9, 7, 15, 7, 12, 15, 9, 11, 7, 13, 12, 11, 13, 6, 7, 14, 9, 13, 15, 14, 8, 13, 6, 5, 12, 7, 5, 11, 12, 14, 15, 14, 15, 9, 8, 9, 14, 5, 6, 8, 6, 5, 12, 9, 15, 5, 11, 6, 8, 13, 12, 5, 12, 13, 14, 11, 8, 5, 6 };
            ReadOnlySpan<int> s2 = new int[] { 8, 9, 9, 11, 13, 15, 15, 5, 7, 7, 8, 11, 14, 14, 12, 6, 9, 13, 15, 7, 12, 8, 9, 11, 7, 7, 12, 7, 6, 15, 13, 11, 9, 7, 15, 11, 8, 6, 6, 14, 12, 13, 5, 14, 13, 13, 7, 5, 15, 5, 8, 11, 14, 14, 6, 14, 6, 9, 12, 9, 12, 5, 15, 8, 8, 5, 12, 9, 12, 5, 14, 6, 8, 13, 6, 5, 15, 13, 11, 11 };

            uint[] h = { 0x67452301U, 0xEFCDAB89U, 0x98BADCFEU, 0x10325476U, 0xC3D2E1F0U };
            int totalBlocks = ((msg.Length + 8) / 64 + 1) * 64;
            byte[] buf = new byte[64];
            uint[] x = new uint[16];

            for (int blk = 0; blk < totalBlocks; blk += 64)
            {
                Array.Clear(buf, 0, 64);
                for (int i = 0; i < 64; i++)
                {
                    int pos = blk + i;
                    if (pos < msg.Length) buf[i] = msg[pos];
                    else if (pos == msg.Length) buf[i] = 0x80;
                }
                if (blk + 64 == totalBlocks)
                {
                    ulong bits = (ulong)msg.Length * 8UL;
                    for (int b = 0; b < 8; b++) buf[56 + b] = (byte)((bits >> (b * 8)) & 0xFFUL);
                }

                for (int i = 0; i < 16; i++)
                {
                    x[i] = (uint)buf[i * 4]
                         | ((uint)buf[i * 4 + 1] << 8)
                         | ((uint)buf[i * 4 + 2] << 16)
                         | ((uint)buf[i * 4 + 3] << 24);
                }

                uint a1 = h[0], b1 = h[1], c1 = h[2], d1 = h[3], e1 = h[4];
                uint a2 = h[0], b2 = h[1], c2 = h[2], d2 = h[3], e2 = h[4];

                for (int j = 0; j < 80; j++)
                {
                    uint f1, k1, f2, k2;
                    if (j < 16) { f1 = b1 ^ c1 ^ d1; k1 = 0x00000000U; f2 = b2 ^ (c2 | ~d2); k2 = 0x50A28BE6U; }
                    else if (j < 32) { f1 = (b1 & c1) | (~b1 & d1); k1 = 0x5A827999U; f2 = (b2 & d2) | (c2 & ~d2); k2 = 0x5C4DD124U; }
                    else if (j < 48) { f1 = (b1 | ~c1) ^ d1; k1 = 0x6ED9EBA1U; f2 = (b2 | ~c2) ^ d2; k2 = 0x6D703EF3U; }
                    else if (j < 64) { f1 = (b1 & d1) | (c1 & ~d1); k1 = 0x8F1BBCDCU; f2 = (b2 & c2) | (~b2 & d2); k2 = 0x7A6D76E9U; }
                    else { f1 = b1 ^ (c1 | ~d1); k1 = 0xA953FD4EU; f2 = b2 ^ c2 ^ d2; k2 = 0x00000000U; }

                    uint t1 = BitOperations.RotateLeft(a1 + f1 + x[r1[j]] + k1, s1[j]) + e1;
                    a1 = e1; e1 = d1; d1 = BitOperations.RotateLeft(c1, 10); c1 = b1; b1 = t1;

                    uint t2 = BitOperations.RotateLeft(a2 + f2 + x[r2[j]] + k2, s2[j]) + e2;
                    a2 = e2; e2 = d2; d2 = BitOperations.RotateLeft(c2, 10); c2 = b2; b2 = t2;
                }

                uint t = h[1] + c1 + d2;
                h[1] = h[2] + d1 + e2;
                h[2] = h[3] + e1 + a2;
                h[3] = h[4] + a1 + b2;
                h[4] = h[0] + b1 + c2;
                h[0] = t;
            }

            byte[] out20 = new byte[20];
            for (int i = 0; i < 5; i++)
            {
                out20[i * 4] = (byte)(h[i] & 0xFFU);
                out20[i * 4 + 1] = (byte)((h[i] >> 8) & 0xFFU);
                out20[i * 4 + 2] = (byte)((h[i] >> 16) & 0xFFU);
                out20[i * 4 + 3] = (byte)((h[i] >> 24) & 0xFFU);
            }
            return out20;
        }

        // =====================================================================
        // --- 6. PURE BECH32 P2WPKH ENCODER / DECODER (bc1q... / ltc1q...) ---
        // =====================================================================

        private const string Bech32Charset = "qpzry9x8gf2tvdw0s3jn54khce6mua7l";

        private static uint Bech32Polymod(ReadOnlySpan<byte> values)
        {
            ReadOnlySpan<uint> gen = new uint[] { 0x3b6a57b2U, 0x26508e6dU, 0x1ea119faU, 0x3d4233ddU, 0x2a1462b3U };
            uint chk = 1;
            foreach (byte v in values)
            {
                uint top = chk >> 25;
                chk = ((chk & 0x1ffffffU) << 5) ^ v;
                for (int i = 0; i < 5; i++)
                {
                    if (((top >> i) & 1U) != 0) chk ^= gen[i];
                }
            }
            return chk;
        }

        private static byte[] Bech32HrpExpand(string hrp)
        {
            byte[] ret = new byte[hrp.Length * 2 + 1];
            for (int i = 0; i < hrp.Length; i++) ret[i] = (byte)(hrp[i] >> 5);
            ret[hrp.Length] = 0;
            for (int i = 0; i < hrp.Length; i++) ret[hrp.Length + 1 + i] = (byte)(hrp[i] & 31);
            return ret;
        }

        public static string EncodeSegWitAddress(string hrp, ReadOnlySpan<byte> witnessProg20)
        {
            if (witnessProg20.Length != 20) throw new ArgumentException("P2WPKH requires 20-byte witness program.");

            // Convert 20 bytes (8-bit) -> 32 groups (5-bit), prefixed with witness version 0
            List<byte> data5 = new(33) { 0 };
            int acc = 0, bits = 0;
            foreach (byte b in witnessProg20)
            {
                acc = (acc << 8) | b;
                bits += 8;
                while (bits >= 5)
                {
                    bits -= 5;
                    data5.Add((byte)((acc >> bits) & 31));
                }
            }
            if (bits > 0) data5.Add((byte)((acc << (5 - bits)) & 31));

            byte[] hrpExp = Bech32HrpExpand(hrp);
            byte[] polyInput = new byte[hrpExp.Length + data5.Count + 6];
            hrpExp.CopyTo(polyInput, 0);
            data5.CopyTo(polyInput, hrpExp.Length);

            uint mod = Bech32Polymod(polyInput) ^ 1U;
            char[] result = new char[hrp.Length + 1 + data5.Count + 6];
            for (int i = 0; i < hrp.Length; i++) result[i] = hrp[i];
            result[hrp.Length] = '1';

            int pos = hrp.Length + 1;
            for (int i = 0; i < data5.Count; i++) result[pos++] = Bech32Charset[data5[i]];
            for (int i = 0; i < 6; i++) result[pos++] = Bech32Charset[(int)((mod >> (5 * (5 - i))) & 31U)];

            return new string(result);
        }

        public static byte[] DecodeSegWitProg20(string address)
        {
            int sep = address.LastIndexOf('1');
            if (sep < 1 || sep + 7 > address.Length) throw new ArgumentException("Invalid Bech32 address.");

            string dataPart = address[(sep + 1)..].ToLowerInvariant();
            if (dataPart.Length != 39 || dataPart[0] != 'q')
                throw new ArgumentException("Only SegWit v0 P2WPKH (39-char data) is supported.");

            int acc = 0, bits = 0;
            byte[] prog20 = new byte[20];
            int outIdx = 0;

            for (int i = 1; i < 33; i++)
            {
                int val = Bech32Charset.IndexOf(dataPart[i]);
                if (val < 0) throw new ArgumentException("Invalid Bech32 character.");
                acc = (acc << 5) | val;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    if (outIdx < 20) prog20[outIdx++] = (byte)((acc >> bits) & 0xFF);
                }
            }
            return prog20;
        }


        // =====================================================================
        // --- 7. PURE RFC 8032 ED25519 VERIFIER ---
        // =====================================================================

        private static readonly BigInteger Ed_P = (BigInteger.One << 255) - 19;
        private static readonly BigInteger Ed_L = (BigInteger.One << 252) + BigInteger.Parse("27742317777372353535851937790883648493");
        private static readonly BigInteger Ed_D = Mod(-121665 * ModInverse(121666, Ed_P), Ed_P);
        private static readonly BigInteger Ed_I = BigInteger.ModPow(2, (Ed_P - 1) / 4, Ed_P);
        private static readonly BigInteger Ed_Bx = BigInteger.Parse("15112221349535400772501151409588531511454012693041857206046113283949847762202");
        private static readonly BigInteger Ed_By = Mod(4 * ModInverse(5, Ed_P), Ed_P);

        private readonly record struct EdPoint(BigInteger X, BigInteger Y, BigInteger Z, BigInteger T);
        private static EdPoint Ed_DecodePoint(ReadOnlySpan<byte> s32)
        {
            byte[] tmp = s32.ToArray();
            int xSign = (tmp[31] >> 7) & 1;
            tmp[31] &= 0x7F;
            BigInteger y = new(tmp, isUnsigned: true, isBigEndian: false);
            if (y >= Ed_P) throw new InvalidOperationException("Invalid Ed25519 point encoding.");

            BigInteger y2 = Mod(y * y, Ed_P);
            BigInteger u = Mod(y2 - 1, Ed_P);
            BigInteger v = Mod(Ed_D * y2 + 1, Ed_P);
            BigInteger v3 = Mod(v * v * v, Ed_P);
            BigInteger v7 = Mod(v3 * v3 * v, Ed_P);
            BigInteger x = Mod(u * v3 * BigInteger.ModPow(u * v7, (Ed_P - 5) / 8, Ed_P), Ed_P);

            BigInteger vx2 = Mod(v * x * x, Ed_P);
            if (vx2 == Mod(-u, Ed_P)) x = Mod(x * Ed_I, Ed_P);
            else if (vx2 != u) throw new InvalidOperationException("Invalid Ed25519 point.");

            if (x == 0 && xSign == 1) throw new InvalidOperationException("Invalid Ed25519 negative zero.");
            if ((x.IsEven ? 0 : 1) != xSign) x = Ed_P - x;

            return new EdPoint(x, y, 1, Mod(x * y, Ed_P));
        }
        private static EdPoint Ed_PointAdd(EdPoint p1, EdPoint p2)
        {
            BigInteger a = Mod((p1.Y - p1.X) * (p2.Y - p2.X), Ed_P);
            BigInteger b = Mod((p1.Y + p1.X) * (p2.Y + p2.X), Ed_P);
            BigInteger c = Mod(2 * p1.T * p2.T * Ed_D, Ed_P);
            BigInteger d = Mod(2 * p1.Z * p2.Z, Ed_P);
            BigInteger e = Mod(b - a, Ed_P);
            BigInteger f = Mod(d - c, Ed_P);
            BigInteger g = Mod(d + c, Ed_P);
            BigInteger h = Mod(b + a, Ed_P);
            return new EdPoint(Mod(e * f, Ed_P), Mod(g * h, Ed_P), Mod(f * g, Ed_P), Mod(e * h, Ed_P));
        }
        private static EdPoint Ed_ScalarMul(BigInteger s, EdPoint p)
        {
            EdPoint q = new(0, 1, 1, 0);
            EdPoint cur = p;
            while (s > 0)
            {
                if (!s.IsEven) q = Ed_PointAdd(q, cur);
                cur = Ed_PointAdd(cur, cur);
                s >>= 1;
            }
            return q;
        }
        public static bool Ed25519_IsOnCurve(ReadOnlySpan<byte> s32)
        {
            if (s32.Length != 32) return false;
            try
            {
                _ = Ed_DecodePoint(s32);
                return true;
            }
            catch { return false; }
        }
        public static bool Ed25519_Verify(ReadOnlySpan<byte> pub32, ReadOnlySpan<byte> message, ReadOnlySpan<byte> sig64)
        {
            if (pub32.Length != 32 || sig64.Length != 64) return false;
            try
            {
                EdPoint A = Ed_DecodePoint(pub32);
                EdPoint R = Ed_DecodePoint(sig64.Slice(0, 32));
                BigInteger s = new(sig64.Slice(32, 32), isUnsigned: true, isBigEndian: false);
                if (s >= Ed_L) return false;

                using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
                sha.AppendData(sig64.Slice(0, 32));
                sha.AppendData(pub32);
                sha.AppendData(message);
                BigInteger k = Mod(new BigInteger(sha.GetHashAndReset(), isUnsigned: true, isBigEndian: false), Ed_L);

                EdPoint B = new(Ed_Bx, Ed_By, 1, Mod(Ed_Bx * Ed_By, Ed_P));
                EdPoint lhs = Ed_ScalarMul(s, B);
                EdPoint rhs = Ed_PointAdd(R, Ed_ScalarMul(k, A));

                return Mod(lhs.X * rhs.Z - rhs.X * lhs.Z, Ed_P) == 0 &&
                       Mod(lhs.Y * rhs.Z - rhs.Y * lhs.Z, Ed_P) == 0;
            }
            catch { return false; }
        }

    }
}





