# Market At Ease Portable

This local desktop-browser edition supports Windows, macOS and Linux using Node.js 20.19 or newer. It provides folder search, file-name search, text-content search and Dutch/English voice commands. The Windows native edition also provides Windows application automation.

## Start

1. Install Node.js on the computer.
2. Run `npm install` inside this directory, then `node server.mjs`.
3. Open the local address printed by the command in a current browser.
4. Add your own absolute folder paths in the settings and save.

For offline speech recognition, install a native whisper.cpp command-line executable (whisper-cli) for your operating system and processor. Put its path and the multilingual GGML model path in the settings. A large-v3-turbo model is recommended. Grant the browser microphone permission. The service only listens on 127.0.0.1 and processes speech locally.

Plain text and common text-based formats are supported by default. Install the local `unzip` command to search Word, Excel, PowerPoint and OpenDocument text. PDF.js extracts text from PDFs locally, including compressed multi-page documents. Scanned pages are rendered locally and processed using Windows OCR, Apple Vision on macOS, or a local Tesseract installation with Dutch and/or English language data on Linux. Content search is limited to documents of up to 20 MB and 200 matching results per search.

Examples:

- Open map Documenten / Open the folder Documents
- Zoek bestand offerte / Find file invoice
- Zoek bestanden met inhoud groene appel / Find files containing green apple

Choose any result to open the folder containing it (or the selected folder itself). Settings are stored per user in the operating system's configuration directory. No personal folders or recordings are supplied in the source repository.

## Test

`node test.mjs` runs the portable search regression checks. Run `node test.mjs --ocr` to include the synthetic image-only PDF test. On Linux install local Tesseract first, including English and Dutch language data. On macOS the system Vision framework performs OCR. Windows, Ubuntu Linux, macOS Apple Silicon and macOS Intel have passed the ordinary, compressed and scanned PDF checks (Windows OCR tested locally), local HTTP service tests and the synthetic Dutch and English spoken-command checks. Real microphone hardware on Mac/Linux has not been tested in hosted CI.

On the actual target computer, run both `node test.mjs --ocr` and `node test-platform.mjs`. These tests create only synthetic documents in a temporary directory and remove them afterward. Then test a spoken Dutch and English query through the browser microphone. The GitHub Actions matrix verifies the file and speech pipelines on hosted machines.
