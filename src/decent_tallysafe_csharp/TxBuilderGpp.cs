using decent_tallysafe_csharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace decent_tallysafe_csharp
{

    public sealed class TxRequestGpp
    {
        public string CoinTag { get; init; } = "tlc";
        public bool IsTestnet { get; init; } = false;
        public uint AccountIndex { get; init; } = 0;
        public string GraphFrom { get; init; } = "gpp_mars.mixoftix.net";
        public string GraphTo { get; init; } = "gpp_mars.mixoftix.net";
        public string WalletTo { get; init; } = "";
        public decimal Amount { get; init; }
        public string OrderId { get; init; } = "";
        public long UtcUnix { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public string CoinSymbolUpper => CoinTag.ToUpperInvariant();
        public string FormattedAmount => Amount.ToString("0.00000000", CultureInfo.InvariantCulture);
        public string CompactAmount => Amount.ToString("0.########", CultureInfo.InvariantCulture);

        public string GetBaseCurvePath()
        {
            string net = IsTestnet ? "testnet" : "mainnet";
            return $"secp256r1|gpp|base58|{net}|{AccountIndex}";
        }

        public string GetCurvePath()
        {
            string coin = CoinTag.Trim().ToLowerInvariant();
            string basePath = GetBaseCurvePath();
            return coin == "gpp" ? basePath : $"{basePath}|{coin}";
        }

        public string ToWireFrame()
        {
            if (string.IsNullOrWhiteSpace(GraphFrom) || string.IsNullOrWhiteSpace(GraphTo))
                throw new ArgumentException("GraphFrom and GraphTo are required.");
            if (!TxBuilderGpp.ValidateWalletAddress(WalletTo, IsTestnet))
                throw new ArgumentException(IsTestnet
                    ? "Invalid Testnet TallyBox recipient address (must start with tboxB...)."
                    : "Invalid Mainnet TallyBox recipient address (must start with boxB...).");
            if (Amount <= 0)
                throw new ArgumentException("GPP transfer amount must be greater than zero.");

            string graphToWire = string.Equals(GraphFrom.Trim(), GraphTo.Trim(), StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : GraphTo.Trim();

            string rawWalletB58 = IsTestnet ? WalletTo[16..] : WalletTo[15..];
            string recipientWire = IsTestnet ? $".{rawWalletB58}" : rawWalletB58;

            return $"sign~{GetCurvePath()}~{GraphFrom.Trim()}|{graphToWire}|{recipientWire}|{CompactAmount}|{OrderId}|{UtcUnix}#";
        }
    }


    public sealed class SignedResultGpp
    {
        public string SenderAddress { get; init; } = "";
        public string PublicKeyB58Compressed { get; init; } = "";
        public string SighashHex { get; init; } = "";
        public string SignatureBase64 { get; init; } = "";
        public string BroadcastOrderCsv { get; init; } = "";
    }

    public static partial class TxBuilderGpp
    {
        private const string Base58Alphabet = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";

        public static string BuildValidDemoRecipientAddress(bool isTestnet)
        {
            // Deterministic 32-byte payload for testing -> valid Base58 + 11-char MD5 checksum
            byte[] seedHash = TallySafeCrypto.Sha256(Encoding.UTF8.GetBytes("TallyBox_TestRecipient_01"));
            string base58RawWallet = Base58Encode(seedHash);
            byte[] md5Bytes = MD5.HashData(Encoding.UTF8.GetBytes(base58RawWallet));
            string md5Hex = TallySafeCrypto.BytesToHex(md5Bytes);

            //string prefix = isTestnet ? "tboxB" : "boxB";
            string prefix = "boxB";

            return $"{prefix}{md5Hex[..11]}{base58RawWallet}";
        }

        public static string Base58Encode(ReadOnlySpan<byte> data)
        {
            BigInteger value = new(data, isUnsigned: true, isBigEndian: true);
            StringBuilder sb = new();

            while (value > 0)
            {
                value = BigInteger.DivRem(value, 58, out BigInteger rem);
                sb.Insert(0, Base58Alphabet[(int)rem]);
            }

            foreach (byte b in data)
            {
                if (b == 0) sb.Insert(0, '1');
                else break;
            }

            return sb.ToString();
        }

        public static (string WalletAddress, string PublicKeyB58Compressed) DeriveTallyBoxIdentity(
            ReadOnlySpan<byte> compPub33,
            bool isTestnet = false)
        {
            if (compPub33.Length != 33 || (compPub33[0] != 0x02 && compPub33[0] != 0x03))
                throw new ArgumentException("Compressed secp256r1 public key must be 33 bytes.");

            string suffix = compPub33[0] == 0x03 ? "1" : "2";
            string base58X = Base58Encode(compPub33.Slice(1, 32));
            string pubKeyB58 = $"{base58X}*{suffix}";

            byte[] sha = TallySafeCrypto.Sha256(Encoding.UTF8.GetBytes(pubKeyB58));
            string base58RawWallet = Base58Encode(sha);
            byte[] md5Bytes = MD5.HashData(Encoding.UTF8.GetBytes(base58RawWallet));
            string md5Hex = TallySafeCrypto.BytesToHex(md5Bytes);

            //string prefix = isTestnet ? "tboxB" : "boxB";
            string prefix = "boxB";

            string walletAddress = $"{prefix}{md5Hex[..11]}{base58RawWallet}";
            return (walletAddress, pubKeyB58);
        }

        public static bool ValidateWalletAddress(string address, bool isTestnet)
        {
            if (string.IsNullOrEmpty(address)) return false;

            string body = address;
            if (isTestnet)
            {
                if (!body.StartsWith("tbox", StringComparison.Ordinal)) return false;
                body = body[1..]; // Strip leading 't' so 'tboxB...' validates identically to 'boxB...'
            }

            if (body.Length < 40 || !body.StartsWith("box", StringComparison.Ordinal)) return false;

            char curveChar = body[3];
            if (curveChar != 'A' && curveChar != 'B' && curveChar != 'C') return false;

            string checksumMd5 = body.Substring(4, 11);
            string base58Part = body[15..];
            byte[] computedMd5 = MD5.HashData(Encoding.UTF8.GetBytes(base58Part));
            string computedHex = TallySafeCrypto.BytesToHex(computedMd5)[..11];

            return string.Equals(checksumMd5, computedHex, StringComparison.OrdinalIgnoreCase);
        }

        // Parses canonical DER ECDSA signature (no trailing sighash byte) -> 64-byte raw (r || s)
        private static byte[] ParseCanonicalDerToRaw64(ReadOnlySpan<byte> der)
        {
            if (der.Length < 8 || der[0] != 0x30)
                throw new InvalidOperationException("Invalid DER sequence header.");

            int seqLen = der[1];
            if (seqLen + 2 != der.Length)
                throw new InvalidOperationException("Invalid DER sequence length.");

            int idx = 2;
            if (der[idx++] != 0x02) throw new InvalidOperationException("Missing DER integer tag for R.");
            int rLen = der[idx++];
            ReadOnlySpan<byte> rBytes = der.Slice(idx, rLen);
            idx += rLen;

            if (der[idx++] != 0x02) throw new InvalidOperationException("Missing DER integer tag for S.");
            int sLen = der[idx++];
            ReadOnlySpan<byte> sBytes = der.Slice(idx, sLen);

            byte[] raw64 = new byte[64];
            CopyDerIntTo32BE(rBytes, raw64.AsSpan(0, 32));
            CopyDerIntTo32BE(sBytes, raw64.AsSpan(32, 32));
            return raw64;
        }

        private static void CopyDerIntTo32BE(ReadOnlySpan<byte> src, Span<byte> dst32)
        {
            if (src.Length > 0 && src[0] == 0x00) src = src.Slice(1);
            if (src.Length > 32) throw new InvalidOperationException("DER integer exceeds 32 bytes.");
            src.CopyTo(dst32.Slice(32 - src.Length));
        }

        public static byte[] ComputeSighash(TxRequestGpp req, string senderAddress)
        {
            string txData =
                $"{req.GraphFrom}~{req.GraphTo}~" +
                $"{senderAddress}~{req.WalletTo}~" +
                $"{req.CoinSymbolUpper}~{req.FormattedAmount}~" +
                $"{req.OrderId}~{req.UtcUnix}";

            return TallySafeCrypto.Sha256(Encoding.UTF8.GetBytes(txData));
        }

        public static SignedResultGpp VerifyAndAssembleSignedTx(
            TxRequestGpp req,
            string deviceR1CompPubHex,
            string deviceSigBase64)
        {
            byte[] compPub33 = TallySafeCrypto.HexToBytes(deviceR1CompPubHex);
            if (compPub33.Length != 33)
                throw new ArgumentException("Compressed secp256r1 public key must be 33 bytes (66 hex chars).");

            var (senderAddress, pubKeyB58) = DeriveTallyBoxIdentity(compPub33, req.IsTestnet);

            string cleanSigB64 = deviceSigBase64.Trim();
            byte[] derSig = Convert.FromBase64String(cleanSigB64);
            byte[] raw64 = ParseCanonicalDerToRaw64(derSig);
            byte[] sighash = ComputeSighash(req, senderAddress);

            if (!TallySafeCrypto.R1_VerifyRaw(compPub33, sighash, raw64))
                throw new InvalidOperationException("secp256r1 DER signature verification failed against device public key.");

            string orderCsv = string.Join("~", new[]
            {
                "tallybox", "parcel_of_transaction",
                "graph_from", req.GraphFrom,
                "graph_to", req.GraphTo,
                "wallet_from", senderAddress,
                "wallet_to", req.WalletTo,
                "order_currency", req.CoinSymbolUpper,
                "order_amount", req.FormattedAmount,
                "order_id", req.OrderId,
                "order_utc_unix", req.UtcUnix.ToString(),
                //"the_sign", Uri.EscapeDataString(cleanSigB64),
                "the_sign", cleanSigB64,
                "publicKey_xy_compressed", pubKeyB58
            });

            return new SignedResultGpp
            {
                SenderAddress = senderAddress,
                PublicKeyB58Compressed = pubKeyB58,
                SighashHex = TallySafeCrypto.BytesToHex(sighash, prefix0x: true),
                SignatureBase64 = cleanSigB64,
                BroadcastOrderCsv = orderCsv
            };
        }

    }
}
