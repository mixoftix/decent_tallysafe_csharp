using decent_tallysafe_csharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;


namespace decent_tallysafe_csharp
{
    public sealed class TxRequestEvm
    {
        public string CoinTag { get; init; } = "eth"; // eth, bnb, etc
        public bool IsTestnet { get; init; } = false;
        public uint AccountIndex { get; init; } = 0;
        public BigInteger ChainId { get; init; } = 1;
        public BigInteger Nonce { get; init; } = 0;
        public string ToAddress { get; init; } = "";  // 0x-prefixed or raw 40-char hex
        public BigInteger ValueWei { get; init; } = 0;
        public BigInteger MaxFeePerGasWei { get; init; } = 0;
        public BigInteger MaxPriorityFeePerGasWei { get; init; } = 0;
        public BigInteger GasLimit { get; init; } = 21000;

        public string GetCurvePath()
        {
            string coin = (CoinTag ?? "eth").Trim().ToLowerInvariant();
            string net = IsTestnet ? "testnet" : "mainnet";
            return $"secp256k1|{coin}|base58|{net}|{AccountIndex}";
        }

        public string ToWireFrame()
        {
            string toClean = ToAddress.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? ToAddress[2..]
                : ToAddress;

            if (toClean.Length != 40)
                throw new ArgumentException("EVM recipient address must be 40 hex characters.");

            return $"sign~{GetCurvePath()}~" +
                   $"{TxBuilderEvm.ToMinimalHex(ChainId)}|" +
                   $"{TxBuilderEvm.ToMinimalHex(Nonce)}|" +
                   $"{toClean.ToLowerInvariant()}|" +
                   $"{TxBuilderEvm.ToMinimalHex(ValueWei)}|" +
                   $"{TxBuilderEvm.ToMinimalHex(MaxFeePerGasWei)}|" +
                   $"{TxBuilderEvm.ToMinimalHex(MaxPriorityFeePerGasWei)}|" +
                   $"{TxBuilderEvm.ToMinimalHex(GasLimit)}#";
        }
    }

    public sealed class SignedResultEvm
    {
        public string SenderAddress { get; init; } = "";
        public string SighashHex { get; init; } = "";
        public string TxHashHex { get; init; } = "";
        public int YParity { get; init; }
        public string RawSignedTxHex { get; init; } = "";
    }

    public static partial class TxBuilderEvm
    {
        public static string ToMinimalHex(BigInteger value)
        {
            if (value < 0) throw new ArgumentException("RLP integers cannot be negative.");
            if (value == 0) return "0";
            string hex = value.ToString("x").TrimStart('0');
            return hex.Length == 0 ? "0" : hex;
        }

        public static byte[] BigIntToMinimalBE(BigInteger value)
        {
            if (value < 0) throw new ArgumentException("RLP integers cannot be negative.");
            if (value == 0) return Array.Empty<byte>();
            return value.ToByteArray(isUnsigned: true, isBigEndian: true);
        }

        public static byte[] RlpEncodeBytes(ReadOnlySpan<byte> data)
        {
            if (data.Length == 1 && data[0] < 0x80)
            {
                return new byte[] { data[0] };
            }
            if (data.Length <= 55)
            {
                byte[] res = new byte[1 + data.Length];
                res[0] = (byte)(0x80 + data.Length);
                data.CopyTo(res.AsSpan(1));
                return res;
            }

            byte[] lenBytes = BigIntToMinimalBE(data.Length);
            byte[] longRes = new byte[1 + lenBytes.Length + data.Length];
            longRes[0] = (byte)(0xB7 + lenBytes.Length);
            lenBytes.CopyTo(longRes, 1);
            data.CopyTo(longRes.AsSpan(1 + lenBytes.Length));
            return longRes;
        }

        public static byte[] RlpEncodeList(IEnumerable<byte[]> encodedItems)
        {
            List<byte> payload = new();
            foreach (byte[] item in encodedItems)
            {
                payload.AddRange(item);
            }

            if (payload.Count <= 55)
            {
                byte[] res = new byte[1 + payload.Count];
                res[0] = (byte)(0xC0 + payload.Count);
                payload.CopyTo(res, 1);
                return res;
            }

            byte[] lenBytes = BigIntToMinimalBE(payload.Count);
            byte[] longRes = new byte[1 + lenBytes.Length + payload.Count];
            longRes[0] = (byte)(0xF7 + lenBytes.Length);
            lenBytes.CopyTo(longRes, 1);
            payload.CopyTo(longRes, 1 + lenBytes.Length);
            return longRes;
        }

        public static bool IsLegacyEip155(TxRequestEvm req) =>
            req.CoinTag.Equals("etc", StringComparison.OrdinalIgnoreCase) ||
            req.ChainId == 61 ||
            req.ChainId == 63;

        public static byte[] BuildUnsignedPayload(TxRequestEvm req)
        {
            byte[] toBytes = TallySafeCrypto.HexToBytes(req.ToAddress);
            if (toBytes.Length != 20)
                throw new ArgumentException("Recipient address must be 20 bytes.");

            if (IsLegacyEip155(req))
            {
                // Legacy EIP-155: RLP([nonce, gasPrice, gasLimit, to, value, data, chainId, 0, 0])
                List<byte[]> legacyItems = new()
                {
                    RlpEncodeBytes(BigIntToMinimalBE(req.Nonce)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.MaxFeePerGasWei)), // gasPrice
                    RlpEncodeBytes(BigIntToMinimalBE(req.GasLimit)),
                    RlpEncodeBytes(toBytes),
                    RlpEncodeBytes(BigIntToMinimalBE(req.ValueWei)),
                    RlpEncodeBytes(Array.Empty<byte>()),   // data = 0x80
                    RlpEncodeBytes(BigIntToMinimalBE(req.ChainId)),
                    RlpEncodeBytes(Array.Empty<byte>()),   // 0 = 0x80
                    RlpEncodeBytes(Array.Empty<byte>())    // 0 = 0x80
                };
                return RlpEncodeList(legacyItems);
            }

            List<byte[]> items = new()
            {
                RlpEncodeBytes(BigIntToMinimalBE(req.ChainId)),
                RlpEncodeBytes(BigIntToMinimalBE(req.Nonce)),
                RlpEncodeBytes(BigIntToMinimalBE(req.MaxPriorityFeePerGasWei)),
                RlpEncodeBytes(BigIntToMinimalBE(req.MaxFeePerGasWei)),
                RlpEncodeBytes(BigIntToMinimalBE(req.GasLimit)),
                RlpEncodeBytes(toBytes),
                RlpEncodeBytes(BigIntToMinimalBE(req.ValueWei)),
                RlpEncodeBytes(Array.Empty<byte>()),   // data = empty bytes (0x80)
                RlpEncodeList(Array.Empty<byte[]>())   // accessList = empty list (0xC0)
            };

            byte[] rlpBody = RlpEncodeList(items);
            byte[] fullPayload = new byte[1 + rlpBody.Length];
            fullPayload[0] = 0x02; // EIP-1559 transaction type envelope
            rlpBody.CopyTo(fullPayload, 1);
            return fullPayload;
        }

        public static byte[] ComputeSighash(TxRequestEvm req)
        {
            return TallySafeCrypto.Keccak256(BuildUnsignedPayload(req));
        }

        public static SignedResultEvm VerifyAndAssembleSignedTx(
            TxRequestEvm req,
            string deviceCompPubHex,
            string deviceSigBase64)
        {
            byte[] compPub33 = TallySafeCrypto.HexToBytes(deviceCompPubHex);
            if (compPub33.Length != 33)
                throw new ArgumentException("Compressed public key must be 33 bytes (66 hex chars).");

            byte[] sigBytes = Convert.FromBase64String(deviceSigBase64.Trim());
            if (sigBytes.Length != 65)
                throw new InvalidOperationException($"Expected 65-byte EVM signature, got {sigBytes.Length} bytes.");

            ReadOnlySpan<byte> r32 = sigBytes.AsSpan(0, 32);
            ReadOnlySpan<byte> s32 = sigBytes.AsSpan(32, 32);
            byte[] sighash = ComputeSighash(req);

            if (!TallySafeCrypto.K1_VerifyRaw(compPub33, sighash, sigBytes.AsSpan(0, 64)))
                throw new InvalidOperationException("ECDSA signature verification failed against device public key.");

            TallySafeCrypto.EcPoint expectedQ = TallySafeCrypto.K1_DecompressPubKey(compPub33);
            int resolvedV = -1;
            for (int v = 0; v <= 1; v++)
            {
                TallySafeCrypto.EcPoint recovered = TallySafeCrypto.K1_EcRecover(sighash, r32, s32, v);
                if (!recovered.IsInfinity && recovered.X == expectedQ.X && recovered.Y == expectedQ.Y)
                {
                    resolvedV = v;
                    break;
                }
            }

            if (resolvedV < 0)
                throw new InvalidOperationException("Could not resolve matching yParity (v) for sender public key.");

            byte[] toBytes = TallySafeCrypto.HexToBytes(req.ToAddress);
            BigInteger rInt = new(r32, isUnsigned: true, isBigEndian: true);
            BigInteger sInt = new(s32, isUnsigned: true, isBigEndian: true);
            byte[] rawTx;

            if (IsLegacyEip155(req))
            {
                // EIP-155 v = chainId * 2 + 35 + yParity (Mordor 63 -> 161 or 162; Mainnet 61 -> 157 or 158)
                BigInteger eip155V = req.ChainId * 2 + 35 + resolvedV;
                List<byte[]> legacySignedItems = new()
                {
                    RlpEncodeBytes(BigIntToMinimalBE(req.Nonce)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.MaxFeePerGasWei)), // gasPrice
                    RlpEncodeBytes(BigIntToMinimalBE(req.GasLimit)),
                    RlpEncodeBytes(toBytes),
                    RlpEncodeBytes(BigIntToMinimalBE(req.ValueWei)),
                    RlpEncodeBytes(Array.Empty<byte>()),
                    RlpEncodeBytes(BigIntToMinimalBE(eip155V)),
                    RlpEncodeBytes(BigIntToMinimalBE(rInt)),
                    RlpEncodeBytes(BigIntToMinimalBE(sInt))
                };
                rawTx = RlpEncodeList(legacySignedItems);
            }
            else
            {
                List<byte[]> signedItems = new()
                {
                    RlpEncodeBytes(BigIntToMinimalBE(req.ChainId)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.Nonce)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.MaxPriorityFeePerGasWei)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.MaxFeePerGasWei)),
                    RlpEncodeBytes(BigIntToMinimalBE(req.GasLimit)),
                    RlpEncodeBytes(toBytes),
                    RlpEncodeBytes(BigIntToMinimalBE(req.ValueWei)),
                    RlpEncodeBytes(Array.Empty<byte>()),
                    RlpEncodeList(Array.Empty<byte[]>()),
                    RlpEncodeBytes(BigIntToMinimalBE(resolvedV)),
                    RlpEncodeBytes(BigIntToMinimalBE(rInt)),
                    RlpEncodeBytes(BigIntToMinimalBE(sInt))
                };

                byte[] signedRlp = RlpEncodeList(signedItems);
                rawTx = new byte[1 + signedRlp.Length];
                rawTx[0] = 0x02;
                signedRlp.CopyTo(rawTx, 1);
            }

            byte[] txHash = TallySafeCrypto.Keccak256(rawTx);

            return new SignedResultEvm
            {
                SenderAddress = TallySafeCrypto.K1_DeriveEthereumAddress(compPub33),
                SighashHex = TallySafeCrypto.BytesToHex(sighash, prefix0x: true),
                TxHashHex = TallySafeCrypto.BytesToHex(txHash, prefix0x: true),
                YParity = resolvedV,
                RawSignedTxHex = TallySafeCrypto.BytesToHex(rawTx, prefix0x: true)
            };
        }


    }
}
