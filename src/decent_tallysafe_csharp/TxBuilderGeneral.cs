using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace decent_tallysafe_csharp
{
    public sealed class TxRequestGeneral
    {
        public string Curve { get; init; } = "secp256k1";   // "secp256k1", "secp256r1", "ed25519"
        public bool IsTestnet { get; init; }
        public uint AccountIndex { get; init; }
        public string RawText { get; init; } = "";
        public string TimestampUtc { get; init; } = "";
        public bool SendSha256Only { get; init; }

        public string NormalizedCurve => (Curve ?? "secp256k1").Trim().ToLowerInvariant();

        public string GetCurvePath()
        {
            string net = IsTestnet ? "testnet" : "mainnet";
            return $"{NormalizedCurve}|general|base58|{net}|{AccountIndex}";
        }

        public string GetCanonicalStampedText()
        {
            string msg = RawText ?? "";
            string stamp = (TimestampUtc ?? "").Trim();
            return string.IsNullOrEmpty(stamp) ? msg : $"{msg}|{stamp}";
        }

        public string ComputeSha256Hex()
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(GetCanonicalStampedText());
            byte[] digest = SHA256.HashData(utf8);
            return Convert.ToHexString(digest).ToLowerInvariant();
        }

        public string GetWirePayloadText()
        {
            return SendSha256Only ? ComputeSha256Hex() : GetCanonicalStampedText();
        }

        public string ToWireFrame()
        {
            if (string.IsNullOrEmpty(RawText))
                throw new ArgumentException("Input text cannot be empty.");

            string payload = GetWirePayloadText();
            if (payload.Contains('#') || payload.Contains('\r') || payload.Contains('\n'))
                throw new ArgumentException("Raw text cannot contain '#', '\\r', or '\\n' frame delimiters (enable 'Send SHA-256' for arbitrary multiline text).");

            return $"sign~{GetCurvePath()}~{payload}#";
        }
    }

    public sealed class SignedResultGeneral
    {
        public string Curve { get; init; } = "secp256k1";
        public bool IsTestnet { get; init; }
        public string CurvePath { get; init; } = "";
        public string PublicKeyHex { get; init; } = "";
        public string MessageText { get; init; } = "";
        public string TimestampUtc { get; init; } = "";
        public string Sha256Hex { get; init; } = "";
        public string SignedWirePayload { get; init; } = "";
        public bool SignedSha256Only { get; init; }
        public string SignatureBase64 { get; init; } = "";
        public string SignatureHex { get; init; } = "";
    }

    public static class TxBuilderGeneral
    {
        public static SignedResultGeneral VerifyAndAssemble(
            TxRequestGeneral req,
            string pubKeyHex,
            string sigBase64)
        {
            string curve = req.NormalizedCurve;
            string cleanB64 = sigBase64.Trim();
            byte[] sigBytes = Convert.FromBase64String(cleanB64);
            string wirePayload = req.GetWirePayloadText();
            byte[] wireBytes = Encoding.UTF8.GetBytes(wirePayload);
            byte[] msgSha256 = SHA256.HashData(wireBytes);

            if (sigBytes.Length != 64)
                throw new InvalidOperationException($"Expected 64-byte signature, got {sigBytes.Length} bytes.");

            byte[] pubBytes = TallySafeCrypto.HexToBytes(pubKeyHex.Trim());
            bool valid = curve switch
            {
                "secp256k1" => TallySafeCrypto.K1_VerifyRaw(pubBytes, msgSha256, sigBytes),
                "secp256r1" => TallySafeCrypto.R1_VerifyRaw(pubBytes, msgSha256, sigBytes),
                "ed25519" => TallySafeCrypto.Ed25519_Verify(pubBytes, msgSha256, sigBytes),

                _ => throw new ArgumentException($"Unsupported curve '{req.Curve}'.")
            };

            if (!valid)
                throw new InvalidOperationException($"Cryptographic signature verification failed on {curve}!");

            return new SignedResultGeneral
            {
                Curve = curve,
                IsTestnet = req.IsTestnet,
                CurvePath = req.GetCurvePath(),
                PublicKeyHex = pubKeyHex.Trim(),
                MessageText = req.RawText ?? "",
                TimestampUtc = (req.TimestampUtc ?? "").Trim(),
                Sha256Hex = req.ComputeSha256Hex(),
                SignedWirePayload = wirePayload,
                SignedSha256Only = req.SendSha256Only,
                SignatureBase64 = cleanB64,
                SignatureHex = Convert.ToHexString(sigBytes).ToLowerInvariant()
            };
        }

        public static void SaveAttestationXml(string filePath, SignedResultGeneral res)
        {
            XDocument doc = new(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("tallysafe_attestation",
                    new XAttribute("version", "1.0"),
                    new XElement("curve", res.Curve),
                    new XElement("network", res.IsTestnet ? "testnet" : "mainnet"),
                    new XElement("path", res.CurvePath),
                    new XElement("pubkey", res.PublicKeyHex),
                    new XElement("timestamp_utc", res.TimestampUtc),
                    new XElement("sha256", res.Sha256Hex),
                    new XElement("sha256_only", res.SignedSha256Only ? "true" : "false"),
                    new XElement("message", res.MessageText),
                    new XElement("signature_b64", res.SignatureBase64)
                )
            );
            doc.Save(filePath);
        }

        public static SignedResultGeneral LoadAttestationXml(string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("Attestation XML file not found.", filePath);

            XDocument doc = XDocument.Load(filePath);
            XElement root = doc.Root ?? throw new InvalidDataException("Invalid XML document.");
            if (!string.Equals(root.Name.LocalName, "tallysafe_attestation", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected <tallysafe_attestation> root element.");

            string curve = ((string?)root.Element("curve") ?? "secp256k1").Trim().ToLowerInvariant();
            string netStr = ((string?)root.Element("network") ?? "mainnet").Trim().ToLowerInvariant();
            bool isTest = netStr == "testnet";
            string path = ((string?)root.Element("path") ?? "").Trim();
            string pubkey = ((string?)root.Element("pubkey") ?? "").Trim();
            string stamp = ((string?)root.Element("timestamp_utc") ?? "").Trim();
            bool shaOnly = string.Equals(((string?)root.Element("sha256_only") ?? "false").Trim(), "true", StringComparison.OrdinalIgnoreCase);
            string msg = (string?)root.Element("message") ?? "";
            string sigB64 = ((string?)root.Element("signature_b64") ?? "").Trim();

            var probe = new TxRequestGeneral
            {
                Curve = curve,
                IsTestnet = isTest,
                RawText = msg,
                TimestampUtc = stamp,
                SendSha256Only = shaOnly
            };

            byte[] sigBytes = Convert.FromBase64String(sigB64);
            return new SignedResultGeneral
            {
                Curve = curve,
                IsTestnet = isTest,
                CurvePath = path,
                PublicKeyHex = pubkey,
                MessageText = msg,
                TimestampUtc = stamp,
                Sha256Hex = probe.ComputeSha256Hex(),
                SignedWirePayload = probe.GetWirePayloadText(),
                SignedSha256Only = shaOnly,
                SignatureBase64 = sigB64,
                SignatureHex = Convert.ToHexString(sigBytes).ToLowerInvariant()
            };
        }

        public static bool VerifyDetached(
            string curve,
            string pubKeyHex,
            string sigBase64,
            string rawText,
            string timestampUtc,
            bool sha256Only,
            out string sha256Hex,
            out string signedWirePayload)
        {
            string normCurve = (curve ?? "secp256k1").Trim().ToLowerInvariant();
            var probe = new TxRequestGeneral
            {
                Curve = normCurve,
                RawText = rawText ?? "",
                TimestampUtc = timestampUtc ?? "",
                SendSha256Only = sha256Only
            };

            sha256Hex = probe.ComputeSha256Hex();
            signedWirePayload = probe.GetWirePayloadText();
            if (string.IsNullOrEmpty(signedWirePayload))
                throw new ArgumentException("Input text cannot be empty.");

            byte[] pubBytes = TallySafeCrypto.HexToBytes(pubKeyHex.Trim());
            byte[] sigBytes = Convert.FromBase64String(sigBase64.Trim());
            if (sigBytes.Length != 64)
                throw new ArgumentException($"Expected 64-byte signature, got {sigBytes.Length} bytes.");

            byte[] wireBytes = Encoding.UTF8.GetBytes(signedWirePayload);
            byte[] msgSha256 = SHA256.HashData(wireBytes);

            return normCurve switch
            {
                "secp256k1" => TallySafeCrypto.K1_VerifyRaw(pubBytes, msgSha256, sigBytes),
                "secp256r1" => TallySafeCrypto.R1_VerifyRaw(pubBytes, msgSha256, sigBytes),
                "ed25519" => TallySafeCrypto.Ed25519_Verify(pubBytes, msgSha256, sigBytes),
                _ => throw new ArgumentException($"Unsupported curve '{curve}'.")
            };
        }
    }
}
