using decent_tallysafe_csharp;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace decent_tallysafe_csharp
{
    public sealed class TxInputUtxo
    {
        public string TxIdHex { get; init; } = ""; // 64-char big-endian hex txid
        public uint Vout { get; init; }
        public ulong AmountSat { get; init; }
    }

    public sealed class TxRequestUtxo
    {
        public string CoinTag { get; init; } = "btc"; // btc or ltc
        public bool IsTestnet { get; init; } = false;
        public uint AccountIndex { get; init; } = 0;
        public List<TxInputUtxo> Inputs { get; init; } = new();
        public string ToAddress { get; init; } = "";  // bc1q/tb1q or ltc1q/tltc1q
        public ulong OutSat { get; init; }
        public ulong FeeSat { get; init; }

        public string ExpectedHrp => (CoinTag.ToLowerInvariant(), IsTestnet) switch
        {
            ("btc", false) => "bc",
            ("btc", true) => "tb",
            ("ltc", false) => "ltc",
            ("ltc", true) => "tltc",
            _ => throw new ArgumentException("Supported UTXO coins are btc and ltc.")
        };

        public string GetCurvePath()
        {
            string coin = (CoinTag ?? "btc").Trim().ToLowerInvariant();
            string net = IsTestnet ? "testnet" : "mainnet";
            return $"secp256k1|{coin}|segwit|{net}|{AccountIndex}";
        }

        public string ToWireFrame(bool isAcousticTonChannel = false)
        {
            if (Inputs.Count == 0 || Inputs.Count > 3)
                throw new ArgumentException("UTXO transactions must contain 1 to 3 inputs.");
            if (isAcousticTonChannel && Inputs.Count > 1)
                throw new InvalidOperationException("TON acoustic channel supports 1 UTXO input only; switch to COM for 2-3 inputs.");

            string expectedPrefix = ExpectedHrp + "1";
            if (!ToAddress.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Recipient address must start with '{expectedPrefix}' for {CoinTag.ToUpperInvariant()} {(IsTestnet ? "Testnet" : "Mainnet")}.");

            ulong totalIn = 0;
            foreach (TxInputUtxo inp in Inputs)
            {
                if (inp.TxIdHex.Length != 64)
                    throw new ArgumentException("Each UTXO TxId must be 64 hex characters.");
                totalIn += inp.AmountSat;
            }

            if (totalIn < OutSat + FeeSat)
                throw new InvalidOperationException($"Insufficient UTXO funds: totalIn={totalIn} < out+fee={OutSat + FeeSat}.");

            string inputsStr = string.Join(",", Inputs.Select(i => $"{i.TxIdHex.ToLowerInvariant()}:{i.Vout}:{i.AmountSat}"));
            return $"sign~{GetCurvePath()}~{inputsStr}|{ToAddress}:{OutSat}|{FeeSat}#";
        }
    }

    public sealed class SignedResultUtxo
    {
        public string SelfAddress { get; init; } = "";
        public ulong ChangeSat { get; init; }
        public string TxIdHex { get; init; } = "";
        public string RawSignedTxHex { get; init; } = "";
    }

    public static partial class TxBuilderUtxo
    {
        public const ulong DustLimitSat = 546UL;
        private const uint SequenceRbf = 0xFFFFFFFDU;
        private const uint SighashAll = 0x01U;

        private static byte[] TxIdHexToLittleEndian(string txidHex)
        {
            byte[] be = TallySafeCrypto.HexToBytes(txidHex);
            if (be.Length != 32) throw new ArgumentException("TxId must be 32 bytes.");
            Array.Reverse(be);
            return be;
        }

        private static byte[] BuildP2wpkhScriptPubKey(ReadOnlySpan<byte> pkh20)
        {
            // P2WPKH: OP_0 <20> <pkh20>
            byte[] script = new byte[22];
            script[0] = 0x00;
            script[1] = 0x14;
            pkh20.CopyTo(script.AsSpan(2));
            return script;
        }

        private static void WriteU32LE(List<byte> buf, uint v)
        {
            Span<byte> tmp = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(tmp, v);
            buf.AddRange(tmp.ToArray());
        }

        private static void WriteU64LE(List<byte> buf, ulong v)
        {
            Span<byte> tmp = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(tmp, v);
            buf.AddRange(tmp.ToArray());
        }

        private static void WriteVarBytes(List<byte> buf, ReadOnlySpan<byte> data)
        {
            if (data.Length >= 0xFD) throw new ArgumentException("Script length exceeds single-byte varint.");
            buf.Add((byte)data.Length);
            buf.AddRange(data.ToArray());
        }

        public static byte[] ComputeInputSighash(
            TxRequestUtxo req,
            int inputIndex,
            ReadOnlySpan<byte> selfPkh20)
        {
            ulong totalIn = 0;
            foreach (TxInputUtxo inp in req.Inputs) totalIn += inp.AmountSat;
            ulong changeSat = totalIn - req.OutSat - req.FeeSat;

            // 1. hashPrevouts
            List<byte> prevouts = new();
            foreach (TxInputUtxo inp in req.Inputs)
            {
                prevouts.AddRange(TxIdHexToLittleEndian(inp.TxIdHex));
                WriteU32LE(prevouts, inp.Vout);
            }
            byte[] hashPrevouts = TallySafeCrypto.DoubleSha256(prevouts.ToArray());

            // 2. hashSequence
            List<byte> sequences = new();
            for (int i = 0; i < req.Inputs.Count; i++) WriteU32LE(sequences, SequenceRbf);
            byte[] hashSequence = TallySafeCrypto.DoubleSha256(sequences.ToArray());

            // 3. hashOutputs (Output 1 recipient + Auto Output 2 self-change if >= 546 sat)
            byte[] toPkh20 = TallySafeCrypto.DecodeSegWitProg20(req.ToAddress);
            List<byte> outputs = new();
            WriteU64LE(outputs, req.OutSat);
            WriteVarBytes(outputs, BuildP2wpkhScriptPubKey(toPkh20));

            if (changeSat >= DustLimitSat)
            {
                WriteU64LE(outputs, changeSat);
                WriteVarBytes(outputs, BuildP2wpkhScriptPubKey(selfPkh20));
            }
            byte[] hashOutputs = TallySafeCrypto.DoubleSha256(outputs.ToArray());

            // 4. BIP-143 Preimage for inputIndex
            byte[] scriptCode = new byte[26];
            scriptCode[0] = 0x19;
            scriptCode[1] = 0x76;
            scriptCode[2] = 0xA9;
            scriptCode[3] = 0x14;
            selfPkh20.CopyTo(scriptCode.AsSpan(4));
            scriptCode[24] = 0x88;
            scriptCode[25] = 0xAC;

            TxInputUtxo targetIn = req.Inputs[inputIndex];
            List<byte> preimage = new();
            WriteU32LE(preimage, 2U); // nVersion = 2
            preimage.AddRange(hashPrevouts);
            preimage.AddRange(hashSequence);
            preimage.AddRange(TxIdHexToLittleEndian(targetIn.TxIdHex));
            WriteU32LE(preimage, targetIn.Vout);
            preimage.AddRange(scriptCode);
            WriteU64LE(preimage, targetIn.AmountSat);
            WriteU32LE(preimage, SequenceRbf);
            preimage.AddRange(hashOutputs);
            WriteU32LE(preimage, 0U); // nLockTime = 0
            WriteU32LE(preimage, SighashAll);

            return TallySafeCrypto.DoubleSha256(preimage.ToArray());
        }

        // Parses DER-encoded ECDSA signature + trailing SIGHASH_ALL (0x01) -> 64-byte raw (r || s)
        private static byte[] ParseDerWithSighashToRaw64(ReadOnlySpan<byte> derWithHash)
        {
            if (derWithHash.Length < 9 || derWithHash[0] != 0x30)
                throw new InvalidOperationException("Invalid DER sequence header.");

            byte actualSighash = derWithHash[derWithHash.Length - 1];
            if (actualSighash != (byte)SighashAll)
                throw new InvalidOperationException($"Unexpected sighash byte 0x{actualSighash:X2} (expected 0x01).");

            int seqLen = derWithHash[1];
            if (seqLen + 3 != derWithHash.Length)
                throw new InvalidOperationException("Invalid DER length.");

            int idx = 2;
            if (derWithHash[idx++] != 0x02) throw new InvalidOperationException("Missing DER integer tag for R.");
            int rLen = derWithHash[idx++];
            ReadOnlySpan<byte> rBytes = derWithHash.Slice(idx, rLen);
            idx += rLen;

            if (derWithHash[idx++] != 0x02) throw new InvalidOperationException("Missing DER integer tag for S.");
            int sLen = derWithHash[idx++];
            ReadOnlySpan<byte> sBytes = derWithHash.Slice(idx, sLen);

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

        public static SignedResultUtxo VerifyAndAssembleSignedTx(
            TxRequestUtxo req,
            string deviceCompPubHex,
            string deviceSigsBase64Csv)
        {
            string coin = req.CoinTag.ToLowerInvariant();
            if (coin != "btc" && coin != "ltc")
                throw new ArgumentException("Supported UTXO coins are btc and ltc.");

            byte[] compPub33 = TallySafeCrypto.HexToBytes(deviceCompPubHex);
            if (compPub33.Length != 33)
                throw new ArgumentException("Compressed public key must be 33 bytes (66 hex chars).");

            byte[] selfPkh20 = TallySafeCrypto.Hash160(compPub33);
            byte[] toPkh20 = TallySafeCrypto.DecodeSegWitProg20(req.ToAddress);

            string[] b64Parts = deviceSigsBase64Csv.Trim().Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (b64Parts.Length != req.Inputs.Count)
                throw new InvalidOperationException($"Expected {req.Inputs.Count} signatures, received {b64Parts.Length}.");

            List<byte[]> verifiedDerSigs = new(req.Inputs.Count);
            for (int i = 0; i < req.Inputs.Count; i++)
            {
                byte[] derWithHash = Convert.FromBase64String(b64Parts[i].Trim());
                byte[] raw64 = ParseDerWithSighashToRaw64(derWithHash);
                byte[] sighash = ComputeInputSighash(req, i, selfPkh20);

                if (!TallySafeCrypto.K1_VerifyRaw(compPub33, sighash, raw64))
                    throw new InvalidOperationException($"ECDSA verification failed on UTXO input #{i}.");

                verifiedDerSigs.Add(derWithHash);
            }

            ulong totalIn = 0;
            foreach (TxInputUtxo inp in req.Inputs) totalIn += inp.AmountSat;
            ulong changeSat = totalIn - req.OutSat - req.FeeSat;
            bool hasChange = changeSat >= DustLimitSat;

            // Assemble final broadcast-ready Native SegWit (P2WPKH) transaction bytes
            List<byte> rawTx = new();
            WriteU32LE(rawTx, 2U); // nVersion = 2
            rawTx.Add(0x00);       // SegWit marker
            rawTx.Add(0x01);       // SegWit flag

            // Inputs (empty scriptSig for P2WPKH)
            rawTx.Add((byte)req.Inputs.Count);
            for (int i = 0; i < req.Inputs.Count; i++)
            {
                rawTx.AddRange(TxIdHexToLittleEndian(req.Inputs[i].TxIdHex));
                WriteU32LE(rawTx, req.Inputs[i].Vout);
                rawTx.Add(0x00);
                WriteU32LE(rawTx, SequenceRbf);
            }

            // Outputs (Recipient + Automatic Self-Change if >= 546 sat)
            rawTx.Add((byte)(hasChange ? 2 : 1));
            WriteU64LE(rawTx, req.OutSat);
            WriteVarBytes(rawTx, BuildP2wpkhScriptPubKey(toPkh20));

            if (hasChange)
            {
                WriteU64LE(rawTx, changeSat);
                WriteVarBytes(rawTx, BuildP2wpkhScriptPubKey(selfPkh20));
            }

            // Witness stack (2 stack items per input -> [der+0x01, compPub33])
            for (int i = 0; i < req.Inputs.Count; i++)
            {
                rawTx.Add(0x02);
                WriteVarBytes(rawTx, verifiedDerSigs[i]);
                WriteVarBytes(rawTx, compPub33);
            }

            WriteU32LE(rawTx, 0U); // nLockTime = 0

            // Compute non-witness TxId (legacy serialization without marker/flag/witness)
            List<byte> legacyTxForId = new();
            WriteU32LE(legacyTxForId, 2U);
            legacyTxForId.Add((byte)req.Inputs.Count);
            for (int i = 0; i < req.Inputs.Count; i++)
            {
                legacyTxForId.AddRange(TxIdHexToLittleEndian(req.Inputs[i].TxIdHex));
                WriteU32LE(legacyTxForId, req.Inputs[i].Vout);
                legacyTxForId.Add(0x00);
                WriteU32LE(legacyTxForId, SequenceRbf);
            }
            legacyTxForId.Add((byte)(hasChange ? 2 : 1));
            WriteU64LE(legacyTxForId, req.OutSat);
            WriteVarBytes(legacyTxForId, BuildP2wpkhScriptPubKey(toPkh20));
            if (hasChange)
            {
                WriteU64LE(legacyTxForId, changeSat);
                WriteVarBytes(legacyTxForId, BuildP2wpkhScriptPubKey(selfPkh20));
            }
            WriteU32LE(legacyTxForId, 0U);

            byte[] txidBytes = TallySafeCrypto.DoubleSha256(legacyTxForId.ToArray());
            Array.Reverse(txidBytes);

            string hrp = req.ExpectedHrp;

            return new SignedResultUtxo
            {
                SelfAddress = TallySafeCrypto.EncodeSegWitAddress(hrp, selfPkh20),
                ChangeSat = hasChange ? changeSat : 0UL,
                TxIdHex = TallySafeCrypto.BytesToHex(txidBytes),
                RawSignedTxHex = TallySafeCrypto.BytesToHex(rawTx.ToArray())
            };
        }
    }
}
