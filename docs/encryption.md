# Encrypted backups (`.irbackup`)

An encrypted backup is a normal ZIP file that is encrypted as a whole. File names, sizes of single files and the manifest are therefore not visible. What remains visible: the file size, the date in the file name and the program list next to it, which contains no login names.

All numbers are little-endian.

## Header (61 bytes)

| Offset | Length | Content |
|---:|---:|---|
| 0 | 8 | `iRbackup` (ASCII) |
| 8 | 1 | format version, `1` |
| 9 | 4 | PBKDF2 iterations (int32), currently 600,000 |
| 13 | 16 | random salt |
| 29 | 32 | HMAC over 8 bytes `FF`, 1 byte `00` and header bytes 0–28 |

## Keys

1. `master = PBKDF2-HMAC-SHA256(password as UTF-8 in Unicode NFC, salt, iterations, 32 bytes)`
2. `encryption key = HMAC-SHA256(master, "iRbackup encryption")`
3. `authentication key = HMAC-SHA256(master, "iRbackup authentication")`

A wrong password is recognised by the HMAC in the header.

## Blocks

The ZIP data is split into blocks of 65,536 bytes. Only the last block may be shorter; it always exists, even if it is empty. Each block is stored as:

| Length | Content |
|---:|---|
| 16 | random IV |
| variable | AES-256-CBC with PKCS#7 padding (65,552 bytes for a full block) |
| 32 | HMAC-SHA256 over block index (int64), last-block flag (1 byte), IV and ciphertext |

Block index (starting at 0) and flag (`1` for the last block, otherwise `0`) are not stored. A changed, swapped, missing or cut-off block therefore fails the check. The HMAC is checked before anything is decrypted.

## Remembered password

Only if the user ticks the option, the password is stored in `%APPDATA%\iRbackup\settings.json`, protected with Windows DPAPI for the current user. Every program running under the same Windows account could read it.

## Limits

- The strength depends on the password. Long passwords are better.
- The encryption uses the algorithms included in the .NET Framework, but the format has not been independently reviewed.
- Settings are restored unencrypted, of course.
