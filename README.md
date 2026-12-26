# TallySafe Host Test Bench (`decent_tallysafe_csharp`)

Reference host test bench, multi-chain transaction builder, offline attestation signer, and hardware signature verifier for the **TallySafe** hardware security module.

> **Wire Protocol Documentation:** See [`PROTOCOL.md`](PROTOCOL.md) for the complete `BIOS` and `FIRM` command specification, framing rules, and canonical domain path layout.

---

## Overview

This repository provides a Windows desktop reference implementation demonstrating how a host application communicates with **TallySafe** (direct or via the isolated **TallyGate** USB bridge), derives deterministic multi-account addresses, signs blockchain transactions and offline XML attestations (`Free Sign`), and verifies signatures both locally and on the physical device OLED (`Free Verify`).

![TallySafe Host Test Bench](tallysafe_testbench.png)

### Supported Transports
* **Native Windows Custom HID (`UsagePage = 0xFF00`):** Zero-dependency `hid.dll` / `setupapi.dll` P/Invoke client supporting 64-byte chunked reports (`VID: 0x0483`, `PID: 0x5741` direct or `PID: 0x5740` via TallyGate).
* **Serial Virtual COM Port (`CDC` / `UART`):** Configurable `115200 bps` or `9600 bps` serial transport.

### Supported Asset Families & Attestation Modes
1. **Family 1 — UTXO (`BTC`, `LTC`):** `secp256k1` (RFC 6979 deterministic ECDSA, Native SegWit `P2WPKH` BIP-143 sighash & witness serialization).
2. **Family 2 — EVM (`ETH`, `BNB`, `ETC`):** `secp256k1` (RFC 6979 deterministic ECDSA, EIP-1559 Type-2 & Legacy EIP-155 assembly & `yParity` recovery).
3. **Family 3 — SOL (`SOL`, `USDC`, `EURC`, `USDT`):** `ed25519` (RFC 8032 EdDSA, Associated Token Account derivation & SPL transfer assembly).
4. **Family 4 — ZKL (`AZM`):** `nnmod251` (`zklock168` modular neural network over $\mathbb{F}_{251}$, deterministic session lock `publock~` rotation & blinded spend signing).
5. **Family 5 — GPP (`GPP`, `2ZR`, `IRR`):** `secp256r1` / NIST P-256 (RFC 6979 deterministic ECDSA, unified `boxB...` identity derivation & DAG order assembly).
6. **Free Sign & Free Verify (`secp256k1`, `secp256r1`, `ed25519`):** Timestamp-bound general message or SHA-256 digest signing (`[ACP]`), portable `<tallysafe_attestation>` XML export/import, and hardware OLED **`Sign Check`** verification (`verify~`).

---

## Repository Structure

| File | Description |
| :--- | :--- |
| `Form1.cs` | Main WinForms test bench UI across all 5 asset families plus `Free Sign` and `Free Verify` tabs. |
| `TallySafeSerialClient.cs` | Unified Windows Native Custom HID (`hid.dll`) and Serial COM framing client. |
| `TallySafeCrypto.cs` | Host-side cryptographic primitives (SHA-256, Hash160, Bech32 SegWit encoding, `secp256k1` / `secp256r1` / `ed25519` verification). |
| `TallyBoxEndpointManager.cs` | Auto-generates and reads `tallybox_wallet_endpoints.xml` on first launch so RPC endpoints and GPP graphs can be customized without recompiling. |
| `TallySafeBroadcaster.cs` | Live RPC / REST balance, nonce, UTXO, blockhash, exchange quote, and raw transaction broadcast helpers. |
| `TxBuilderUtxo.cs` | Native SegWit (`P2WPKH`) multi-input transaction builder for `BTC` and `LTC`. |
| `TxBuilderEvm.cs` | EIP-1559 and Legacy EIP-155 transaction builder and signature assembler for `ETH`, `BNB`, and `ETC`. |
| `TxBuilderSol.cs` | Native `SOL` and SPL token (`USDC`, `EURC`, `USDT`) transaction builder and ATA helper. |
| `TxBuilderZkl.cs` | `nnmod251` (`zklock168`) session lock and spend builder for `AZM`. |
| `TxBuilderGpp.cs` | `secp256r1` unified `boxB...` derivation and DAG order assembly for `GPP`, `2ZR`, and `IRR`. |
| `TxBuilderGeneral.cs` | General message / SHA-256 attestation builder, detached verifier, and `<tallysafe_attestation>` XML serializer. |
| `PROTOCOL.md` | Full command reference for `BIOS` (`0x08000000`) and `FIRM` (`0x08004000`). |

---

## Security & Audit Scope

* **Air-Gapped Key Isolation:** Private entropy never leaves the TallySafe hardware vault. All signing requests require physical user inspection and `[ACP]` button approval on the device OLED.
* **Dual Host & Silicon Verification:** Signed transactions and XML attestations are verified mathematically on the host and can be independently verified on the unlocked TallySafe OLED (`Sign Check`) so a compromised OS cannot spoof a valid signature verdict.
* **One-Way Device Identity:** USB serial descriptors and `HUID#` queries expose only a one-way SHA-256 hardware identifier (`TallySafe_USB_HUID:`), never raw silicon UIDs.

---

## Acknowledgments

Huge thanks to my AI assistants **Google Gemini** and **Microsoft Copilot** for the late-night register dives, wire protocol brainstorming, and sanity-checking every byte from the MCU up to the C# test bench.

---

## License

Copyright (c) 2026 **shahiN Noursalehi**. All rights reserved.

This repository is published strictly for **academic, research, and security audit purposes**. Viewing, studying, forking, and submitting public pull requests are permitted; running, compiling, modifying, distributing, or using this code outside this repository is prohibited. See [`LICENSE`](LICENSE) for full terms.
