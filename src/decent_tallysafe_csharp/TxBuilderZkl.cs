using System;
using System.Globalization;
using System.Text;

namespace decent_tallysafe_csharp
{
    public sealed class TxRequestZkl
    {
        public string CoinTag { get; init; } = "azm";
        public bool IsTestnet { get; init; } = true;
        public uint AccountIndex { get; init; } = 0;
        public uint SessionIndex { get; init; } = 0;
        public string ToAddress { get; init; } = "";
        public decimal Amount { get; init; }

        public string CoinSymbolUpper => (CoinTag ?? "azm").Trim().ToUpperInvariant();
        public string CompactAmount => Amount.ToString("0.########", CultureInfo.InvariantCulture);

        public string GetCurvePath()
        {
            string coin = (CoinTag ?? "azm").Trim().ToLowerInvariant();
            string net = IsTestnet ? "testnet" : "mainnet";
            return $"nnmod251|{coin}|zklock168|{net}|{AccountIndex}";
        }

        public string ToPubLockWireFrame(uint? overrideSession = null)
        {
            uint sess = overrideSession ?? SessionIndex;
            return $"publock~{GetCurvePath()}~{sess}#";
        }

        public string ToSignWireFrame()
        {
            if (string.IsNullOrWhiteSpace(ToAddress))
                throw new ArgumentException("Recipient lock or address is required.");
            if (Amount <= 0m)
                throw new ArgumentException("Transfer amount must be greater than zero.");

            return $"sign~{GetCurvePath()}~{ToAddress.Trim()}|{CompactAmount}|{SessionIndex}#";
        }
    }

    public sealed class SignedResultZkl
    {
        public string CurvePath { get; init; } = "";
        public uint AccountIndex { get; init; }
        public uint BurnedSessionIndex { get; init; }
        public string SpentLockHex { get; init; } = "";
        public string NextChangeLockHex { get; init; } = "";
        public string TxDigestHex { get; init; } = "";
        public string SignatureBase64 { get; init; } = "";
        public string SignatureHex { get; init; } = "";
    }

    public static class TxBuilderZkl
    {
        public static byte[] ComputeTxDigest(TxRequestZkl req)
        {
            // Exact match to adapter_tx_zkp.c: SHA256("AZM|<to_addr>|<amount>")
            string preimage = $"{req.CoinSymbolUpper}|{req.ToAddress.Trim()}|{req.CompactAmount}";
            return TallySafeCrypto.Sha256(Encoding.UTF8.GetBytes(preimage));
        }

        public static string ParsePubLockPayload(string payload, out uint sessionIndex)
        {
            sessionIndex = 0;
            string[] parts = payload.Trim().Split('|', 2);
            if (parts.Length == 2 && uint.TryParse(parts[0], out uint parsedSess))
            {
                sessionIndex = parsedSess;
                return parts[1].Trim();
            }
            return payload.Trim();
        }

        public static SignedResultZkl AssembleSignedSpend(
            TxRequestZkl req,
            string spentLockHex,
            string nextChangeLockHex,
            string deviceSigBase64)
        {
            string cleanB64 = deviceSigBase64.Trim();
            byte[] sigBytes = Convert.FromBase64String(cleanB64);
            if (sigBytes.Length != 32)
                throw new InvalidOperationException($"Expected 32-byte NN251 signature, got {sigBytes.Length} bytes.");

            byte[] txDigest = ComputeTxDigest(req);

            return new SignedResultZkl
            {
                CurvePath = req.GetCurvePath(),
                AccountIndex = req.AccountIndex,
                BurnedSessionIndex = req.SessionIndex,
                SpentLockHex = spentLockHex.Trim(),
                NextChangeLockHex = nextChangeLockHex.Trim(),
                TxDigestHex = TallySafeCrypto.BytesToHex(txDigest),
                SignatureBase64 = cleanB64,
                SignatureHex = TallySafeCrypto.BytesToHex(sigBytes)
            };
        }
    }
}
