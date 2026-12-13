# VirusTotal extension for Cairo Desktop

Checks files against [VirusTotal](https://www.virustotal.com) using the
[VirusTotal API v3](https://docs.virustotal.com/reference/overview) and your own API key.

## Features

- **Scan with VirusTotal** in the right-click menu of desktop icons and menu bar stacks.
- **Menu bar extra** (shield icon): *Scan File...*, *Look Up Hash...*, *VirusTotal Settings...*.
  You can also drop files onto the icon (up to 4 at a time).
- Files are checked by **SHA-256 hash first**, so nothing leaves your machine unless you choose to.
- If VirusTotal has never seen a file, you can **upload it for analysis** (opt-in, with a warning).
  Files up to 32 MB are posted directly; larger files (up to 650 MB) use an upload URL.
  The extension then polls the analysis every 20 seconds for up to 5 minutes.
- Results show the detection ratio, per-category counts, threat label, last analysis date, the vendors
  that flagged the file, and a link to the full report.

## Commands

The extension registers Cairo commands, which can be invoked through the command service:

| Identifier | Parameters | Description |
|---|---|---|
| `VirusTotal.ScanFile` | `Path` (optional) | Scan a file. Prompts for one when `Path` is omitted. |
| `VirusTotal.LookUpHash` | `Hash` (optional) | Look up an MD5, SHA-1 or SHA-256. Prompts when omitted. |
| `VirusTotal.OpenSettings` | | Open the settings dialog. |

## Setup

1. Get `CairoDesktop.VirusTotal.dll` for your Cairo build (`net6.0-windows` for the default 64-bit installer,
   `net10.0-windows` for ARM64, `net480` for the .NET Framework installers) from the latest
   [Build](../../../../actions/workflows/build.yml) run's artifacts or a release. With the
   [Extension Manager](../CairoDesktop.ExtensionManager), install `josuave/cairo-extensions` and pick VirusTotal.
2. Otherwise copy the DLL into `%LocalAppData%\Cairo Desktop\Extensions`.
3. Restart Cairo. Open *VirusTotal Settings...* from the shield icon and paste your API key
   (from <https://www.virustotal.com/gui/my-apikey>).

To build locally: `git submodule update --init`, then `dotnet build src/CairoDesktop.VirusTotal -c Release`.

## Privacy and limits

- The API key is stored in `%LocalAppData%\Cairo Desktop\VirusTotal\settings.json`, encrypted with
  Windows DPAPI for the current user. It is never written in plain text.
- Uploading can be turned off entirely in settings; then only hashes are sent.
- Uploaded files are shared with VirusTotal's security community. Don't upload private documents.
- Free community keys allow 4 requests per minute and 500 per day. The extension reports quota errors
  instead of retrying.
