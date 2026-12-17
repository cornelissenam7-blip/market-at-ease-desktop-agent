# Third-party notices

Market At Ease Desktop Agent has independently developed desktop automation source code. The optional speech module uses the following separate third-party components. Their licenses remain applicable to those components.

- [whisper.cpp, build b5907](https://github.com/ggml-org/whisper.cpp/releases/tag/b5907), MIT license: [license](https://github.com/ggml-org/whisper.cpp/blob/b5907/LICENSE)
- [OpenAI Whisper](https://github.com/openai/whisper), MIT license: [license](https://github.com/openai/whisper/blob/main/LICENSE)
- [Whisper GGML model conversions](https://huggingface.co/ggerganov/whisper.cpp), MIT licensing as indicated in the model repository.

The source repository does not redistribute the runtime or model; `setup-speech.ps1` downloads them separately from the respective official sources. If distributing a prepackaged build, include the applicable license texts and notices from the upstream binaries and models. Codex is an optional, independently installed OpenAI application and is not bundled.

### PDF processing (optional local dependency)

Mozilla PDF.js (pdfjs-dist 5.6.205) is provided under Apache License 2.0. Its source and license are available in the installed npm package. @napi-rs/canvas 0.1.100 is an optional MIT-licensed dependency used to render scanned pages. Tesseract is an optional local OCR executable on macOS/Linux, licensed Apache 2.0; language packs and native dependencies are installed by the user. No personal documents, user indexes, installed model files or node_modules are tracked in the repository.
