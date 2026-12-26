# TallySafe Wire Protocol Specification (`BIOS` & `FIRM`)

## 1. Transport & Framing

TallySafe communicates over three identical ASCII command transports:
1. **USB Custom HID (`UsagePage = 0xFF00`):** Fixed 64-byte IN/OUT reports (`Report ID 0x00` + 64-byte payload, zero-padded on the right). Multi-packet commands and replies are streamed across consecutive 64-byte HID reports.
2. **USB Virtual COM Port (CDC):** Full-speed USB serial stream (`VID: 0x0483`, `PID: 0x5741` direct or `PID: 0x5740` via TallyGate).
3. **Hardware UART (`USART1` / `USART2`):** `115200 bps` default (`9600 bps` when `PA1` baud jumper is grounded), or `38400 bps` on the isolated TallyGate board-to-board bridge.

### Frame Delimiters
* **Host Request (`TX`):** `<command>[~<tag>][~<payload>]#`
* **Device Reply (`RX`):** `<command>[~<tag>][~<payload>]#\r\n`
* Carriage returns (`\r`) and line feeds (`\n`) are ignored on input; `#` marks the end of every frame.

---

## 2. Canonical Domain Path Format (`<path>`)

Key derivation and signing frames use a 5-part or 6-part pipe-delimited path:

```text
<curve>|<domain>|<edition>|<network>|<account>[|<token>]
```

* **`<curve>`:** `secp256k1`, `secp256r1`, `ed25519`, or `nnmod251`.
* **`<domain>`:** `eth`, `bnb`, `etc`, `btc`, `ltc`, `gpp`, `sol`, `azm`, or `general`.
* **`<edition>`:** `segwit` for `btc`/`ltc`, `zklock168` for `nnmod251`, and `base58` for all others.
* **`<network>`:** `mainnet` or `testnet` (checked against chain IDs and network flags).
* **`<account>`:** Decimal index `0` to `999999` with no leading zeros except `"0"`.
* **`<token>` *(optional 6th part)*:** `usdc`, `eurc`, or `usdt` on `ed25519|sol|base58|<net>|<acct>|<token>`, or `irr` / `2zr` on `secp256r1|gpp|base58|<net>|<acct>|<token>`.

---

## 3. `BIOS` App Command Dictionary (`0x08000000`)

| Command | Wire Format | Description | Expected Reply |
| :--- | :--- | :--- | :--- |
| **`PING`** | `PING#` | Identifies active bootloader mode and application base address. | `PONG~BIOS_APP~08004000#` |
| **`HUID`** | `HUID#` | Returns the 24-character uppercase hex one-way hashed device ID (`SHA256("TallySafe_USB_HUID:" \|\| UID)`). | `HUID~<24_HEX_HUID>#` |
| **`FIRM`** | `FIRM#` | Validates installed `FIRM` app (`0x08004000`), forces USB re-enumeration, and reboots into `FIRM`. | `FIRM~OK~08004000#` *(or `FIRM~ERR~NO_APP#`)* |
| **`CHECKSUM`** | `CHECKSUM~<byte_len>~<64_hex_sha256>#` | Registers expected firmware binary length (`16..245760` B on F401) and SHA-256 digest prior to `ERASE~`. | `CHECKSUM~OK#` *(or `CHECKSUM~ERR~<LEN\|HEX\|FMT>#`)* |
| **`ERASE`** | `ERASE~08004000~<page_count>#` | Displays `Erase & Flash?` with expected SHA-256 on OLED; erases `FIRM` flash sectors upon physical `[Y]` press. | `ERASE~waiting#` -> `ERASE~OK~08004000#` *(or `ERASE~rejected#`)* |
| **`WRITE`** | `WRITE~<8_hex_addr>~<hex_data>#` | Writes up to `256` bytes (`512` hex chars) sequentially starting at `0x08004000` (first chunk buffered in RAM until `FINAL#`). | `WRITE~OK~<8_HEX_ADDR>#` *(or `WRITE~ERR~<LOCKED\|SEQ\|FLASH>#`)* |
| **`FINAL`** | `FINAL#` | Verifies full SHA-256 over buffered vector table + written flash, prompts `Commit?` on OLED, and writes vector table + size tag upon `[ACP]`. | `FINAL~waiting#` -> `FINAL~OK~08004000#` *(or `FINAL~ERR~MISMATCH#` / `FINAL~rejected#`)* |

---

## 4. `FIRM` App Command Dictionary (`0x08004000`)

### 4.1 System, Identity & Diagnostics

| Command | Wire Format | Works While Locked? | Description & Expected Reply |
| :--- | :--- | :--- | :--- |
| **`PING`** | `PING#` | **Yes** | `PONG~FIRM_APP~LOCKED#` (at PIN gate) or `PONG~FIRM_APP~READY#` (unlocked). |
| **`HUID`** | `HUID#` | **Yes** | `HUID~<24_HEX_HUID>#` (identical one-way hardware ID across `BIOS` and `FIRM`). |
| **`BIOS`** | `BIOS#` | **No** (`BIOS~err~locked#`) | Writes `0xB00710AD` magic token to top of SRAM and reboots into `BIOS`. Reply: `BIOS~OK~08000000#`. |
| **`eepdump`** | `eepdump~<chip_0_or_1>~<offset>#` | **No** (`eepdump~err~locked#`) | Dumps `64` bytes (`128` hex chars) from raw EEPROM Chip A (`0`) or Chip B (`1`) at a 64-byte aligned offset (`0..4032`). Reply: `eepdump~<chip>~<128_hex>#`. |

### 4.2 Public Key & Session Lock Derivation (No Button Approval Required)

| Command | Wire Format | Works While Locked? | Description & Expected Reply |
| :--- | :--- | :--- | :--- |
| **`pubkey`** | `pubkey~<path>#` | **No** (`pubkey~err~locked#`) | Derives compressed ECC (`66` hex) or Ed25519 (`64` hex) public key. Rejects `nnmod251` with `pubkey~err~curve#`. Reply: `pubkey~<path>~<pub_hex>#`. |
| **`publock`** | `publock~nnmod251\|<azm\|general>\|zklock168\|<net>\|<acct>~<session_idx>#` | **No** (`publock~err~locked#`) | Derives deterministic 32-byte (`64` hex) `zklock168` session lock `A_n` (`session_idx` = `0..999999`). Reply: `publock~<path>~<session_idx>\|<64_hex_lock>#`. |

### 4.3 Hardware OLED Signature Verification (`verify~`)

Unlike pre-login status queries, `verify~` requires an unlocked `FIRM` session (`verify~err~locked#` at the PIN gate, or `verify~err~busy#` when another screen is active).

* **Wire Format:** `verify~<secp256k1|secp256r1|ed25519>~<pub_hex>|<sig_b64>|<raw_msg>#`
* **Digest Rule:** Checks the 64-byte signature against `SHA256(raw_msg)` across all three supported curves (`secp256k1`, `secp256r1`, and `ed25519`).
* **OLED `Sign Check` Flow:**
  1. Immediately returns `verify~<curve>~waiting#`.
  2. Shows the 5-row **`Sign Check`** verdict on the OLED (`Curve`, `Pub`, `Stamp`, `Msg`, and `Verdict: Verified` or `Verdict: Failed`) along with `[OK]` and `[EXP]` buttons.
  3. Sends `verify~<curve>~valid#` or `verify~<curve>~invalid#` once the user acknowledges the screen with `[OK]`.

### 4.4 Transaction & Message Signing (Requires Physical `[ACP]` Approval on OLED)

Every `sign~` command immediately replies `sign~<path>~waiting#`, renders a unified 5-row summary on the OLED (`Coin` / `Chain` / `To` / `Amt` / `Fee`, or `Curve` / `Domain` / `Edition` / `Chain` / `Msg`), and waits for physical user confirmation:
* **Approve (`[F1: ACP]`):** `sign~<path>~<sig_b64>#`
* **Reject (`[F4: REJ]`):** `sign~<path>~rejected#`

| Family / Type | Wire Format | Payload Structure & Signature Output |
| :--- | :--- | :--- |
| **EVM (`ETH`, `BNB`, `ETC`)** | `sign~secp256k1\|<coin>\|base58\|<net>\|<acct>~<payload>#` | `<chainId_hex>\|<nonce_hex>\|<to_hex40>\|<val_hex>\|<maxFee_hex>\|<maxPrio_hex>\|<gas_hex>` -> Base64 `64B` RFC 6979 `(r\|\|s)` |
| **UTXO (`BTC`, `LTC`)** | `sign~secp256k1\|<coin>\|segwit\|<net>\|<acct>~<payload>#` | `<txid:vout:amtSat,...>\|<to_bech32>:<outSat>\|<feeSat>` (`1..3` inputs) -> Comma-separated Base64 `64B` RFC 6979 `(r\|\|s)` per input |
| **GPP (`GPP`, `2ZR`, `IRR`)** | `sign~secp256r1\|<coin>\|base58\|<net>\|<acct>[\|<token>]~<payload>#` | `<gFrom>\|<gTo>\|<to_b58>\|<amt>\|<orderId>\|<unix>` -> Base64 `64B` RFC 6979 `(r\|\|s)` |
| **Solana & SPL (`SOL`, `USDC`, `EURC`, `USDT`)** | `sign~ed25519\|sol\|base58\|<net>\|<acct>[\|<token>]~<payload>#` | `<m\|t>\|<to_hex64>\|<rawAmt>\|<feeLamports>\|<blockhash_hex64>` -> Base64 `64B` RFC 8032 Ed25519 signature |
| **AZM ZK-Lock (`nnmod251`)** | `sign~nnmod251\|azm\|zklock168\|<net>\|<acct>~<payload>#` | `<to_addr>\|<amount>\|<session_idx>` -> Base64 `32B` blinded `the_sign` |
| **General Raw Message** | `sign~<curve>\|general\|<edition>\|<net>\|<acct>~<raw_text>#` | Any UTF-8/ASCII text -> Base64 `64B` (`secp256k1`/`secp256r1`/`ed25519`) or `32B` (`nnmod251` `zklock168`, `session_idx = 0`) |

### 4.5 Pedersen Zero-Knowledge Proof Commands (Requires Physical `[ACP]` Approval on OLED)

Supported curves for standalone ZKP commands: `secp256k1`, `secp256r1`, `ristretto255`.

| Command | Wire Format | Description & Expected Reply |
| :--- | :--- | :--- |
| **`zkp_lock`** | `zkp_lock~<curve>~<v_hex64>\|<r_hex64>#` | Computes `L = SHA256(v·G + r·H)`. Reply: `zkp_lock~<curve>~<64_hex_L>#`. |
| **`zkp_commit`** | `zkp_commit~<curve>~<v_hex64>\|<r_hex64>#` | Outputs compressed Pedersen commitment point `C = v·G + r·H`. Reply: `zkp_commit~<curve>~<64_or_66_hex_C>#`. |
| **`zkp_prove`** | `zkp_prove~<curve>~<v_hex64>\|<r_hex64>\|<msg_hex>[\|<kv_hex64>\|<kr_hex64>]#` | Generates 96-byte (`192` hex) Schnorr opening proof `(R \|\| s_v \|\| s_r)` for `C`. Reply: `zkp_prove~<curve>~<192_hex_proof>#`. |
| **`zkp_spend`** | `zkp_spend~<coin>~<to_addr>\|<amt>\|<v_hex64>\|<r_hex64>[\|<kv_hex64>\|<kr_hex64>]#` | Signs ZKP spend bound to `SHA256("<COIN>\|<to_addr>\|<amt>")`. Reply: `zkp_spend~<coin>~<192_hex_proof>#`. |

---

## 5. Wire Protocol Sample Transcripts (`TX` / `RX`)

### 5.1 Device Handshake & Identity
```text
TX >> PING#
RX << PONG~FIRM_APP~READY#

TX >> HUID#
RX << HUID~CA0FFF8419F3D8EF1A8B3383#
```

### 5.2 Public Key & Session Lock Derivation
```text
# EVM (Ethereum Mainnet, Account #0)
TX >> pubkey~secp256k1|eth|base58|mainnet|0#
RX << pubkey~secp256k1|eth|base58|mainnet|0~03d7faf384dd9b0a5a097b8094d371ff1fab8e8286c9c010015f2ecf7cb439dda8#

# UTXO (Bitcoin Native SegWit Mainnet, Account #0)
TX >> pubkey~secp256k1|btc|segwit|mainnet|0#
RX << pubkey~secp256k1|btc|segwit|mainnet|0~0279be667ef9dcbbac55a06295ce870b07029bfcdb2dce28d959f2815b16f81798#

# GPP (TallyCoin Mainnet, Account #0)
TX >> pubkey~secp256r1|gpp|base58|mainnet|0#
RX << pubkey~secp256r1|gpp|base58|mainnet|0~034f8b2c19e03a7d65128490ab3c5e71f28904d6b1a3c7e59201486b3d5f7a9c0e#

# Solana & SPL Token (Devnet, Account #0)
TX >> pubkey~ed25519|sol|base58|testnet|0#
RX << pubkey~ed25519|sol|base58|testnet|0~f7bfe84715fe1138f8c4e4dbc3e88dd49f36997210c5ffd622536ff8f13683bf#

TX >> pubkey~ed25519|sol|base58|testnet|0|usdc#
RX << pubkey~ed25519|sol|base58|testnet|0|usdc~f7bfe84715fe1138f8c4e4dbc3e88dd49f36997210c5ffd622536ff8f13683bf#

# Modular NN ZK-Lock (AZM Testnet, Account #0, Genesis Session #0 & Next Change Session #1)
TX >> publock~nnmod251|azm|zklock168|testnet|0~0#
RX << publock~nnmod251|azm|zklock168|testnet|0~0|a05cf787e36b3d9dc7d659e60098a340d1ab15f9bd17e2407ffb8b26e5b47397#

TX >> publock~nnmod251|azm|zklock168|testnet|0~1#
RX << publock~nnmod251|azm|zklock168|testnet|0~1|61949df4264f8849afcd6720eb9922b3fcdd67c9ceecdbe1de888a5aaa7f6bbe#
```

### 5.3 Transaction & Message Signing (With OLED `[ACP]` Approval)
```text
# General Raw Message Sign (secp256k1, RFC 6979 Deterministic ECDSA)
TX >> sign~secp256k1|general|base58|mainnet|0~Hello TallySafe!#
RX << sign~secp256k1|general|base58|mainnet|0~waiting#
RX << sign~secp256k1|general|base58|mainnet|0~iupbt0Gnl1oTOD31zTMKYFlbUNucjxldHl1qAxqooOqha/NB8NkrhZB2RAkqDZzfzsRNqwfPixDj28SgBhX5lA==#

# EVM EIP-1559 Transfer (Sepolia Chain ID 11155111 = 0xaa36a7)
TX >> sign~secp256k1|eth|base58|testnet|0~aa36a7|0|ca4cba00112233445566778899aabbccddee8d747|38d7ea4c68000|b2d05e00|3b9aca00|5208#
RX << sign~secp256k1|eth|base58|testnet|0~waiting#
RX << sign~secp256k1|eth|base58|testnet|0~<88_char_Base64_64B_ECDSA_sig>#

# UTXO Native SegWit Transfer (Bitcoin Testnet4, 1 Input)
TX >> sign~secp256k1|btc|segwit|testnet|0~7447c3814882c965c506ad401e47b62b0428ff48b97777faecc2365d6c0eb31e:0:50000|tb1qa4lf8x9e6f00112233445566778899aabbcc:15000|350#
RX << sign~secp256k1|btc|segwit|testnet|0~waiting#
RX << sign~secp256k1|btc|segwit|testnet|0~<88_char_Base64_64B_ECDSA_sig>#

# Solana Devnet Transfer (0.05 SOL = 50000000 lamports)
TX >> sign~ed25519|sol|base58|testnet|0~t|7447c3814882c965c506ad401e47b62b0428ff48b97777faecc2365d6c0eb31e|50000000|5000|4f8b2c19e03a7d65128490ab3c5e71f28904d6b1a3c7e59201486b3d5f7a9c0e#
RX << sign~ed25519|sol|base58|testnet|0~waiting#
RX << sign~ed25519|sol|base58|testnet|0~<88_char_Base64_64B_Ed25519_sig>#

# AZM ZK-Lock Spend (nnmod251, Session #0)
TX >> sign~nnmod251|azm|zklock168|testnet|0~azm1qrecipientaddr|25.5|0#
RX << sign~nnmod251|azm|zklock168|testnet|0~waiting#
RX << sign~nnmod251|azm|zklock168|testnet|0~Gkhf+oy2cgY2qqtou3lP2tdfIpwbR4TWbMGSBd0CZ2k=#
```

### 5.4 Stateless Signature Verification (`verify~`)
```text
# Valid Signature Check (Works Locked or Unlocked)
TX >> verify~secp256k1~03d7faf384dd9b0a5a097b8094d371ff1fab8e8286c9c010015f2ecf7cb439dda8|iupbt0Gnl1oTOD31zTMKYFlbUNucjxldHl1qAxqooOqha/NB8NkrhZB2RAkqDZzfzsRNqwfPixDj28SgBhX5lA==|Hello TallySafe!#
RX << verify~secp256k1~valid#

# Tampered Message Check ('!' -> '?')
TX >> verify~secp256k1~03d7faf384dd9b0a5a097b8094d371ff1fab8e8286c9c010015f2ecf7cb439dda8|iupbt0Gnl1oTOD31zTMKYFlbUNucjxldHl1qAxqooOqha/NB8NkrhZB2RAkqDZzfzsRNqwfPixDj28SgBhX5lA==|Hello TallySafe?#
RX << verify~secp256k1~invalid#

TX >> verify~ed25519~669c0c00d8eb9068a99908f643b0b38ffc59d69a5433f911b3d9e848e7dbcc71|<sig_b64>|Hello TallySafe!|2026-12-26 15:31:50 UTC#
RX << verify~ed25519~waiting#
RX << verify~ed25519~valid#
```

### 5.5 BIOS Firmware Upgrade Flow
```text
TX >> BIOS#
RX << BIOS~OK~08000000#

TX >> PING#
RX << PONG~BIOS_APP~08004000#

TX >> CHECKSUM~62716~<64_hex_firmware_sha256>#
RX << CHECKSUM~OK#

TX >> ERASE~08004000~62#
RX << ERASE~waiting#
RX << ERASE~OK~08004000#

TX >> WRITE~08004000~<512_hex_bytes>#
RX << WRITE~OK~08004000#

TX >> FINAL#
RX << FINAL~waiting#
RX << FINAL~OK~08004000#

TX >> FIRM#
RX << FIRM~OK~08000000#
```
