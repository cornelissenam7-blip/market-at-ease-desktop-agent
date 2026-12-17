# Market At Ease Desktop Agent

A native Windows desktop assistant for controlled, text-driven desktop actions, written independently in C# using Windows UI Automation and Win32 input APIs.

**Status: public community beta v0.3.0-beta.1.** The local engine executes a small, explicit command language. An optional Codex advisor converts natural-language requests into a proposed list of supported commands, which the user reviews before execution. The product is intended for accessible Windows applications and browser windows.

## Run on Windows

- Windows 10 or 11, x64, .NET Framework 4.8 or newer.
- Build from the project folder using `powershell -ExecutionPolicy RemoteSigned -File .\build.ps1`.
- Open `dist\Market At Ease Desktop Agent.exe`.
- Select the exact target window and click **Bekijk venster** to display accessible control names.
- Type a command (one per line), then click **Uitvoeren**. **Stop** cancels between input events and steps.

Examples:

```text
bekijk
klik op Testknop
typ Hallo
scroll omlaag 3
druk op enter
open https://example.com
```

The application validates commands before they run. A missing or ambiguous click target stops the sequence. The text field clears when a sequence is submitted, allowing the next instruction to be entered. It only sends physical input when the selected window is foreground. Scroll requests are capped at ten wheel steps, with cancellation checks between individual events. Window focus changes can interrupt a run.

## Optional AI

Install the officially signed Windows Codex application and sign into your own ChatGPT account. The advisor detects the current Microsoft Store package by its registered package identity and verifies the executable's OpenAI signature. Click **AI-voorstel** to request a proposal. You are asked before a request and visible control labels are passed to Codex. The proposal stays in the input field for review and must be executed explicitly. The app validates every proposed line against the supported command language. It passes no API key and never stores your ChatGPT credentials.

The local commands do not need an account, network connection, or extra AI subscription. Codex access and limits depend on your own account. The CLI is an optional external component and is not included in the distribution.

## Project layout

- `MainWindow.cs` — Windows interface, action queue and cancellation
- `CommandPlanner.cs` — supported command grammar and validation
- `DesktopController.cs` — window selection, UI Automation and Win32 input
- `CodexAdvisor.cs` — optional natural-language proposal integration
- `tests/TestWindow.cs` — synthetic Windows test surface
- `build.ps1` — reproducible local build

Run the parser and enumeration smoke test with `dist\Market At Ease Desktop Agent.exe --self-test`. See `TESTING.md` for manual checks and known limits.

## Commercial direction

The preview is intended to validate real workflows. The source and binaries in this repository are made available under the Market At Ease source terms in `LICENSE.txt`.

## Identieke bestanden opruimen

Type `ruim dubbele bestanden op` or use the **dubbele bestanden** button. Select the folder to scan, then review the list. The program groups files by size and SHA-256 contents, keeping the oldest copy (or the first path alphabetically for equal timestamps). It skips hidden/system files, directory links and its own quarantine. Only checked copies are moved after confirmation. The retained copy and candidate are rechecked byte-for-byte immediately before moving. Changed or inaccessible candidates are reported and skipped.

The quarantine is named `MarketAtEase-Quarantaine` in the folder you selected. Its dated subfolder preserves the original relative directory structure, so files can be put back; no permanent deletion is performed and disk space is only freed after you separately remove quarantined files. The operation does not require Codex or a selected application window.

## Local speech recognition (Nederlands / English)

Install the optional Whisper runtime using `powershell -ExecutionPolicy RemoteSigned -File .\setup-speech.ps1`. The installer verifies the official Windows archive and multilingual model checksums. The default model is Whisper large-v3-turbo quantized to Q5, approximately 547 MiB. The application records audio from the chosen Windows microphone in 16 kHz mono PCM and transcribes it locally. No microphone audio is sent to Codex or another service by this feature.

Select **Nederlands** or **English**, choose a microphone, click **Microfoon**, wait for the signal indicator, speak your command and click either **Opname afronden** button. The recognized text is inserted into the command field for review. During transcription, Annuleer cancels the recognition. Local commands execute as before; use AI-voorstel for a complex natural-language instruction if necessary. Recognition accuracy varies with pronunciation and microphone quality. An automated test uses a Dutch and an English test voice and demonstrates language selection. Real microphone speech still needs the user's own test.


If recognition is empty, use **Beluister opname** to hear the latest local recording. The recording is kept in memory until the next recording or app close. The app shows the audio duration during processing and the Realtek input is captured in its native stereo format before conversion for Whisper.

## Local folder index

Open **Index instellen** to select the folders you want searchable by voice or text. Add individual folders or choose all accessible local folders. The selection and index are stored in the current Windows account's Local AppData directory. A fresh installation starts with no selected folders. The index is refreshed in the background every ten minutes while the app is running.

The repository excludes generated executables, local folder indexes, personal folder selections, and recordings. Distribute the program files only, without local index or audio data.

## File search and other operating systems

With your own mappen selected via **Index instellen**, enter or speak:
- Zoek bestand offerte
- Zoek bestanden met inhoud groene appel
- Find files containing green apple

Name search supports all accessible files. Content search supports text and Office ZIP/XML formats (Word, Excel, PowerPoint and OpenDocument). PDFs use local PDF.js for compressed and standard documents. Scanned pages use the local Windows OCR engine or Tesseract. For PDF support install Node.js 20.19+ and run npm install in portable before distributing. The search is local and limited to documents of up to 20 MB and a maximum of 200 results.

The portable desktop-browser version in [portable/README.md](portable/README.md) provides bilingual local speech and file/folder search for Windows, macOS and Linux. Native Windows UI Automation remains in the Windows edition.

## Community beta feedback

Please report bugs and feature ideas in [GitHub Issues](../../issues) or [Discussions](../../discussions). Include your OS, beta version, steps to reproduce and expected/actual behavior. Remove personal paths, recordings, credentials and customer information before posting.
