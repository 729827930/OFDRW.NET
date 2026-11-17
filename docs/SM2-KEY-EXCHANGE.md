# SM2 Key Exchange (GB/T 32918.3-2016), SM3-KDF & HMAC-SM3

Increment 306 adds pure managed GB/T 32918.3-2016 SM2 key agreement, SM3-based key derivation (§5.4.3), key confirmation (`S1/SB` and `S2/SA`), and RFC 2104 HMAC-SM3 in `Ofdrw.Tool.Sm2KeyExchange`.

## Implemented Scope

- **API (`src/Ofdrw.Tool/Sm2KeyExchange.cs`)**:
  - `Sm2KeyExchange.ComputeSharedSecret(...)` supporting Initiator A (`isInitiator: true`) and Responder B (`isInitiator: false`) over `sm2p256v1`, cofactor `h = 1`, `w = 127` (`2^w + (x & (2^w - 1))`), `t = (d + x_bar * r) mod n`, shared point `U = [h * t] * (P_peer + [x_bar_peer] * R_peer)`, SM3 `ZA`/`ZB`, `KDF(xU || yU || ZA || ZB, keyBytes)`, and confirmation tags `S1/SB = SM3(0x02 || yU || inner)` and `S2/SA = SM3(0x03 || yU || inner)`.
  - `Sm2KeyExchange.VerifyConfirmation(expected, received)` constant-time tag comparison (`CryptographicOperations.FixedTimeEquals`).
  - `Sm2KeyExchange.KdfSm3(z, keyBytes, limits)` with 32-bit big-endian counter blocks bounded by `Sm2KeyExchangeLimits.MaxKeyBytes` (default `4096`, hard cap `1 MiB`).
  - `Sm2KeyExchange.HmacSm3(key, data)` (64-byte SM3 block size, pre-hashes keys `> 64` bytes with SM3).
- **CLI (`samples/Ofdrw.Cli/Sm2KeyExchangeCommands.cs`)**:
  - `sm2-kx-kat` — runs built-in deterministic SM2 key-exchange + HMAC-SM3 self-test (`ALICE123@YAHOO.COM` <-> `BILL456@YAHOO.COM`).
  - `sm2-kx <spec.json> [--out=<path>]` — derives shared secret, shared point `U`, `ZA`, `ZB`, and confirmation tags (`initiator` or `responder`, hex or UTF-8 user IDs, optional empty user ID override).
  - `hmac-sm3 <keyHex> <dataHex>` — computes lowercase hex RFC 2104 HMAC-SM3 digest.
- **Safety Boundaries**:
  - Rejects invalid private scalars (`0` or `>= N`), off-curve or malformed peer public keys, non-positive or over-budget key byte lengths, and UserID payloads above `MaxUserIdBytes`.
  - Uses synthetic keys/ephemerals passed by callers only; no network calls or OS/key-store access.
