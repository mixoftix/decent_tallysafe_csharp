using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace decent_tallysafe_csharp
{
    public sealed class SolSplTokenDef
    {
        public string Tag { get; init; } = "";
        public string Label { get; init; } = "";
        public byte Decimals { get; init; }
        public string MainnetMintBase58 { get; init; } = "";
        public string DevnetMintBase58 { get; init; } = "";
    }

    public sealed class TxRequestSol
    {
        public string CoinTag { get; init; } = "sol"; // "sol", "usdc", "eurc", "usdt"
        public bool IsTestnet { get; init; } = true;
        public uint AccountIndex { get; init; } = 0;
        public string ToAddressBase58 { get; init; } = "";
        public ulong RawAmount { get; init; }         // lamports for SOL; 10^-6 units for USDC/EURC/USDT
        public ulong FeeLamports { get; init; } = 5000;
        public string RecentBlockhashBase58 { get; init; } = "";

        public string GetCurvePath()
        {
            string tag = (CoinTag ?? "sol").Trim().ToLowerInvariant();
            string net = IsTestnet ? "testnet" : "mainnet";
            return tag == "sol"
                ? $"ed25519|sol|base58|{net}|{AccountIndex}"
                : $"ed25519|sol|base58|{net}|{AccountIndex}|{tag}";
        }

        public string ToWireFrame()
        {
            string tag = (CoinTag ?? "sol").Trim().ToLowerInvariant();
            if (tag != "sol" && !TxBuilderSol.SplTokens.ContainsKey(tag))
                throw new ArgumentException($"Unsupported Solana coin tag: '{CoinTag}'.");

            byte[] toPub32 = TxBuilderSol.Base58Decode32(ToAddressBase58.Trim());
            byte[] blockhash32 = TxBuilderSol.Base58Decode32(RecentBlockhashBase58.Trim());

            if (RawAmount == 0)
                throw new ArgumentException("Transfer amount must be greater than 0.");
            if (FeeLamports == 0 || FeeLamports > 1_000_000_000UL)
                throw new ArgumentException("SOL fee must be between 1 and 1,000,000,000 lamports.");

            string net = IsTestnet ? "t" : "m";
            string toHex = TallySafeCrypto.BytesToHex(toPub32);
            string bhHex = TallySafeCrypto.BytesToHex(blockhash32);

            return $"sign~{GetCurvePath()}~{net}|{toHex}|{RawAmount}|{FeeLamports}|{bhHex}#";
        }
    }

    public sealed class SignedResultSol
    {
        public string CoinLabel { get; init; } = "SOL";
        public string SenderAddressBase58 { get; init; } = "";
        public string SourceAtaBase58 { get; init; } = "";
        public string DestAtaBase58 { get; init; } = "";
        public string SignatureBase58 { get; init; } = "";
        public string RawSignedTxBase64 { get; init; } = "";
        public string MessageHex { get; init; } = "";
    }

    public static partial class TxBuilderSol
    {
        private const string Base58Alphabet = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";

        public const string SplTokenProgramBase58 = "TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA";
        public const string AtaProgramBase58 = "ATokenGPvbdGVxr1b2hvZbsiqW5xWH25efTNsLJA8knL";
        public const ulong AtaRentLamports = 2_039_280UL; // 0.00203928 SOL (165-byte SPL Token Account rent-exempt minimum)

        public static readonly Dictionary<string, SolSplTokenDef> SplTokens =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["usdc"] = new SolSplTokenDef
                {
                    Tag = "usdc",
                    Label = "USDC",
                    Decimals = 6,
                    MainnetMintBase58 = "EPjFWdd5AufqSSqeM2qN1xzybapC8G4wEGGkZwyTDt1v",
                    DevnetMintBase58 = "4zMMC9srt5Ri5X14GAgXhaHii3GnPAEERYPJgZJDncDU"
                },
                ["eurc"] = new SolSplTokenDef
                {
                    Tag = "eurc",
                    Label = "EURC",
                    Decimals = 6,
                    MainnetMintBase58 = "HzwqbKZw8HxMN6bF2yFZNrht3c2iXXzpKcFu7uBEDKtr",
                    DevnetMintBase58 = "HzwqbKZw8HxMN6bF2yFZNrht3c2iXXzpKcFu7uBEDKtr"
                },
                ["usdt"] = new SolSplTokenDef
                {
                    Tag = "usdt",
                    Label = "USDT",
                    Decimals = 6,
                    MainnetMintBase58 = "Es9vMFrzaCERmJfrF4H2FYD4KCoNkY11McCe8BenwNYB",
                    DevnetMintBase58 = "BR4yGT4yzLNdEhHVFN6sSPZC5hVotsSC7BaWEJd6oiuP"
                }
            };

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
            return sb.Length == 0 ? "1" : sb.ToString();
        }

        public static byte[] Base58Decode32(string base58)
        {
            if (string.IsNullOrWhiteSpace(base58))
                throw new ArgumentException("Base58 string cannot be empty.");

            BigInteger val = 0;
            foreach (char c in base58)
            {
                int idx = Base58Alphabet.IndexOf(c);
                if (idx < 0)
                    throw new ArgumentException($"Invalid Base58 character '{c}'.");
                val = val * 58 + idx;
            }

            int leadingOnes = 0;
            while (leadingOnes < base58.Length && base58[leadingOnes] == '1') leadingOnes++;

            byte[] raw = val == 0 ? Array.Empty<byte>() : val.ToByteArray(isUnsigned: true, isBigEndian: true);
            int totalLen = leadingOnes + raw.Length;
            if (totalLen != 32)
                throw new ArgumentException($"Decoded Base58 value must be exactly 32 bytes (got {totalLen}).");

            byte[] out32 = new byte[32];
            Buffer.BlockCopy(raw, 0, out32, leadingOnes, raw.Length);
            return out32;
        }

        public static byte[] BuildTransferMessage150(TxRequestSol req, ReadOnlySpan<byte> fromPub32)
        {
            if (fromPub32.Length != 32)
                throw new ArgumentException("Sender Ed25519 public key must be 32 bytes.");

            byte[] toPub32 = Base58Decode32(req.ToAddressBase58.Trim());
            byte[] blockhash32 = Base58Decode32(req.RecentBlockhashBase58.Trim());

            byte[] msg = new byte[150];
            msg[0] = 0x01; // 1 signer
            msg[1] = 0x00; // 0 read-only signed
            msg[2] = 0x01; // 1 read-only unsigned
            msg[3] = 0x03; // Account count = 3
            fromPub32.CopyTo(msg.AsSpan(4, 32));
            toPub32.CopyTo(msg.AsSpan(36, 32));
            // msg[68..99] = SystemProgram (32 zero bytes)
            blockhash32.CopyTo(msg.AsSpan(100, 32));
            msg[132] = 0x01; // Instruction count = 1
            msg[133] = 0x02; // Program ID index = 2 (SystemProgram)
            msg[134] = 0x02; // 2 account indices
            msg[135] = 0x00; // From
            msg[136] = 0x01; // To
            msg[137] = 0x0C; // Data length = 12 bytes
            BinaryPrimitives.WriteUInt32LittleEndian(msg.AsSpan(138, 4), 2U); // Transfer
            BinaryPrimitives.WriteUInt64LittleEndian(msg.AsSpan(142, 8), req.RawAmount);

            return msg;
        }

        public static bool TryGetSplToken(string coinTag, out SolSplTokenDef token)
        {
            return SplTokens.TryGetValue(coinTag.Trim(), out token!);
        }
        public static byte[] DeriveAtaPda(ReadOnlySpan<byte> owner32, ReadOnlySpan<byte> mint32)
        {
            if (owner32.Length != 32 || mint32.Length != 32)
                throw new ArgumentException("Owner and Mint must be 32 bytes.");

            byte[] tokenProg = Base58Decode32(SplTokenProgramBase58);
            byte[] ataProg = Base58Decode32(AtaProgramBase58);
            byte[] marker = Encoding.ASCII.GetBytes("ProgramDerivedAddress");

            byte[] input = new byte[32 + 32 + 32 + 1 + 32 + marker.Length];
            owner32.CopyTo(input.AsSpan(0, 32));
            tokenProg.CopyTo(input.AsSpan(32, 32));
            mint32.CopyTo(input.AsSpan(64, 32));
            ataProg.CopyTo(input.AsSpan(97, 32));
            marker.CopyTo(input.AsSpan(129, marker.Length));

            for (int bump = 255; bump >= 0; bump--)
            {
                input[96] = (byte)bump;
                byte[] candidate = SHA256.HashData(input);
                if (!TallySafeCrypto.Ed25519_IsOnCurve(candidate))
                    return candidate;
            }

            throw new InvalidOperationException("Failed to derive off-curve Associated Token Account PDA.");
        }

        public static string DeriveAtaAddressBase58(string ownerWalletBase58, string mintBase58)
        {
            byte[] owner32 = Base58Decode32(ownerWalletBase58.Trim());
            byte[] mint32 = Base58Decode32(mintBase58.Trim());
            return Base58Encode(DeriveAtaPda(owner32, mint32));
        }

        public static byte[] BuildTransferCheckedMessage214(
            TxRequestSol req,
            SolSplTokenDef token,
            ReadOnlySpan<byte> fromPub32,
            out string srcAtaB58,
            out string dstAtaB58)
        {
            if (fromPub32.Length != 32)
                throw new ArgumentException("Sender Ed25519 public key must be 32 bytes.");

            byte[] toPub32 = Base58Decode32(req.ToAddressBase58.Trim());
            byte[] blockhash32 = Base58Decode32(req.RecentBlockhashBase58.Trim());
            string mintB58 = req.IsTestnet ? token.DevnetMintBase58 : token.MainnetMintBase58;
            byte[] mint32 = Base58Decode32(mintB58);
            byte[] tokProg32 = Base58Decode32(SplTokenProgramBase58);

            byte[] srcAta32 = DeriveAtaPda(fromPub32, mint32);
            byte[] dstAta32 = DeriveAtaPda(toPub32, mint32);

            srcAtaB58 = Base58Encode(srcAta32);
            dstAtaB58 = Base58Encode(dstAta32);

            // Exact 214-byte legacy message matching STM32 SOL_SignCanonical Path B
            byte[] msg = new byte[214];
            msg[0] = 0x01; // 1 required signer ([0] From Wallet)
            msg[1] = 0x00; // 0 read-only signed
            msg[2] = 0x02; // 2 read-only unsigned ([3] Mint, [4] TokenProgram)
            msg[3] = 0x05; // 5 accounts total

            fromPub32.CopyTo(msg.AsSpan(4, 32));   // [0] From Wallet (Signer + Fee Payer)
            srcAta32.CopyTo(msg.AsSpan(36, 32));   // [1] Source ATA
            dstAta32.CopyTo(msg.AsSpan(68, 32));   // [2] Destination ATA
            mint32.CopyTo(msg.AsSpan(100, 32));    // [3] Whitelisted Token Mint
            tokProg32.CopyTo(msg.AsSpan(132, 32)); // [4] SPL Token Program

            blockhash32.CopyTo(msg.AsSpan(164, 32)); // Recent Blockhash

            msg[196] = 0x01; // 1 instruction
            msg[197] = 0x04; // Program ID index = 4 (SPL Token Program)
            msg[198] = 0x04; // 4 account indices: [src_ata, mint, dst_ata, owner]
            msg[199] = 0x01; // [1] src_ata
            msg[200] = 0x03; // [3] mint
            msg[201] = 0x02; // [2] dst_ata
            msg[202] = 0x00; // [0] owner (From Wallet)

            msg[203] = 0x0A; // Instruction data length = 10 bytes
            msg[204] = 0x0C; // TokenInstruction::TransferChecked = 12 (0x0C)
            BinaryPrimitives.WriteUInt64LittleEndian(msg.AsSpan(205, 8), req.RawAmount);
            msg[213] = token.Decimals;

            return msg;
        }

        public static byte[] BuildCreateAtaAndTransferCheckedMessage320(
            TxRequestSol req,
            SolSplTokenDef token,
            ReadOnlySpan<byte> fromPub32,
            out string srcAtaB58,
            out string dstAtaB58)
        {
            if (fromPub32.Length != 32)
                throw new ArgumentException("Sender Ed25519 public key must be 32 bytes.");

            byte[] toPub32 = Base58Decode32(req.ToAddressBase58.Trim());
            byte[] blockhash32 = Base58Decode32(req.RecentBlockhashBase58.Trim());
            string mintB58 = req.IsTestnet ? token.DevnetMintBase58 : token.MainnetMintBase58;
            byte[] mint32 = Base58Decode32(mintB58);
            byte[] tokProg32 = Base58Decode32(SplTokenProgramBase58);
            byte[] ataProg32 = Base58Decode32(AtaProgramBase58);

            byte[] srcAta32 = DeriveAtaPda(fromPub32, mint32);
            byte[] dstAta32 = DeriveAtaPda(toPub32, mint32);

            srcAtaB58 = Base58Encode(srcAta32);
            dstAtaB58 = Base58Encode(dstAta32);

            // Exact 320-byte legacy message matching STM32 SOL_SignCanonical Path B2
            byte[] msg = new byte[320];
            msg[0] = 0x01; // 1 required signer ([0] From Wallet)
            msg[1] = 0x00; // 0 read-only signed
            msg[2] = 0x05; // 5 read-only unsigned ([3..7])
            msg[3] = 0x08; // 8 accounts total

            fromPub32.CopyTo(msg.AsSpan(4, 32));   // [0] From Wallet (Signer, Writable)
            srcAta32.CopyTo(msg.AsSpan(36, 32));   // [1] src_ata (Writable)
            dstAta32.CopyTo(msg.AsSpan(68, 32));   // [2] dst_ata (Writable - Newly Created)
            toPub32.CopyTo(msg.AsSpan(100, 32));   // [3] to_pub (Read-Only Unsigned)
            mint32.CopyTo(msg.AsSpan(132, 32));    // [4] mint (Read-Only Unsigned)
            // msg[164..195] = SystemProgram (32 zero bytes) [5]
            tokProg32.CopyTo(msg.AsSpan(196, 32)); // [6] TokenProgram (Read-Only Unsigned)
            ataProg32.CopyTo(msg.AsSpan(228, 32)); // [7] ATAProgram (Read-Only Unsigned)

            blockhash32.CopyTo(msg.AsSpan(260, 32)); // Recent Blockhash

            msg[292] = 0x02; // 2 instructions

            // Instruction 0: CreateAssociatedTokenAccountIdempotent (data = [0x01])
            msg[293] = 0x07; // Program ID index = 7 (ATAProgram)
            msg[294] = 0x06; // 6 account indices: [payer(0), dst_ata(2), owner(3), mint(4), sys(5), tok(6)]
            msg[295] = 0x00;
            msg[296] = 0x02;
            msg[297] = 0x03;
            msg[298] = 0x04;
            msg[299] = 0x05;
            msg[300] = 0x06;
            msg[301] = 0x01; // Data length = 1 byte
            msg[302] = 0x01; // CreateIdempotent = 1

            // Instruction 1: TransferChecked
            msg[303] = 0x06; // Program ID index = 6 (TokenProgram)
            msg[304] = 0x04; // 4 account indices: [src_ata(1), mint(4), dst_ata(2), owner(0)]
            msg[305] = 0x01;
            msg[306] = 0x04;
            msg[307] = 0x02;
            msg[308] = 0x00;
            msg[309] = 0x0A; // Data length = 10 bytes
            msg[310] = 0x0C; // TokenInstruction::TransferChecked = 12
            BinaryPrimitives.WriteUInt64LittleEndian(msg.AsSpan(311, 8), req.RawAmount);
            msg[319] = token.Decimals;

            return msg;
        }


        public static SignedResultSol VerifyAndAssembleSignedTx(
            TxRequestSol req,
            string deviceEd25519PubHex,
            string deviceSigBase64)
        {
            byte[] pub32 = TallySafeCrypto.HexToBytes(deviceEd25519PubHex);
            if (pub32.Length != 32)
                throw new ArgumentException("Ed25519 public key must be 32 bytes (64 hex chars).");

            byte[] sig64 = Convert.FromBase64String(deviceSigBase64.Trim());
            if (sig64.Length != 64)
                throw new InvalidOperationException($"Expected 64-byte Ed25519 signature, got {sig64.Length} bytes.");

            string tag = (req.CoinTag ?? "sol").Trim().ToLowerInvariant();
            byte[] msg;
            string coinLabel;
            string srcAtaB58 = "";
            string dstAtaB58 = "";

            if (tag == "sol")
            {
                coinLabel = "SOL";
                msg = BuildTransferMessage150(req, pub32);
            }
            else if (TryGetSplToken(tag, out var splToken))
            {
                bool isAtaInit = req.FeeLamports >= AtaRentLamports;
                coinLabel = isAtaInit ? $"{splToken.Label} (+ATA)" : splToken.Label;
                msg = isAtaInit
                    ? BuildCreateAtaAndTransferCheckedMessage320(req, splToken, pub32, out srcAtaB58, out dstAtaB58)
                    : BuildTransferCheckedMessage214(req, splToken, pub32, out srcAtaB58, out dstAtaB58);
            }
            else
            {
                throw new ArgumentException($"Unsupported Solana coin tag: '{req.CoinTag}'.");
            }

            if (!TallySafeCrypto.Ed25519_Verify(pub32, msg, sig64))
                throw new InvalidOperationException("Ed25519 signature verification failed against device public key.");

            byte[] wireTx = new byte[1 + 64 + msg.Length];
            wireTx[0] = 0x01;
            Buffer.BlockCopy(sig64, 0, wireTx, 1, 64);
            Buffer.BlockCopy(msg, 0, wireTx, 65, msg.Length);

            return new SignedResultSol
            {
                CoinLabel = coinLabel,
                SenderAddressBase58 = Base58Encode(pub32),
                SourceAtaBase58 = srcAtaB58,
                DestAtaBase58 = dstAtaB58,
                SignatureBase58 = Base58Encode(sig64),
                RawSignedTxBase64 = Convert.ToBase64String(wireTx),
                MessageHex = TallySafeCrypto.BytesToHex(msg)
            };
        }
    }
}
