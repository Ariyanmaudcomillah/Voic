# Speech Model Licenses & Redistribution Policy

Universal Voice Typing **does not bundle** large speech recognition model weights inside the application repository or installer. Instead, models are downloaded on-demand by the user through the **Language Manager** from official open-source repositories, verified via cryptographic checksums (`SHA-256` / `SHA-1`), and stored in the user's local application data folder (`%LocalAppData%\UniversalVoiceTyping\Models`).

---

## 1. Shared Multilingual & Bangla-Specialized Model Architecture

All four initial languages—**Bengali (`bn`)**, **Arabic (`ar`)**, **English (`en`)**, and **Urdu (`ur`)**—can be powered by a **single shared multilingual OpenAI Whisper GGML model file**, or you can pair it with **Bangla Pro Q4 (`whisper-bengali-medium-q4`)**, a fine-tuned Bengali-only medium model for higher offline Bengali accuracy.

| Model ID | Filename | Scope | Download Size | License | Source | SHA-256 / SHA-1 Verification |
|---|---|---|---|---|---|---|
| `whisper-bengali-medium-q4` | `ggml-bengali-medium-q4_0.bin` | `bn` only | 444,538,567 bytes (~423.9 MiB) | Apache-2.0 | `huggingface.co/SayedShaun/bengali-whisper-medium-ggml` | SHA-256: `6ccc65d58a7915f8d9a6d3d45ec2d6d10c784bd2c7b40a5a6b053712040b51d1` |
| `whisper-tiny` | `ggml-tiny.bin` | `bn, ar, en, ur` | 77,691,713 bytes (~74.1 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-1: `bd577a113a864445d4c299885e0cb97d4ba92b5f` |
| `whisper-base` | `ggml-base.bin` | `bn, ar, en, ur` | 147,951,465 bytes (~141.1 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe` |
| `whisper-small` | `ggml-small.bin` | `bn, ar, en, ur` | 487,601,967 bytes (~465.0 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b` |
| `whisper-medium-q5` | `ggml-medium-q5_0.bin` | `bn, ar, en, ur` | 539,212,467 bytes (~514.2 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `19fea4b380c3a618ec4723c3eef2eb785ffba0d0538cf43f8f235e7b3b34220f` |
| `whisper-large-v3-turbo-q5` | `ggml-large-v3-turbo-q5_0.bin` | `bn, ar, en, ur` | 574,041,195 bytes (~547.4 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2` |

---

## 2. Upstream Model Licenses (MIT & Apache-2.0)

- **OpenAI Whisper & `whisper.cpp` GGML Weights (MIT):** Copyright (c) 2022 OpenAI & Copyright (c) 2023–2026 Georgi Gerganov and contributors (`https://github.com/ggml-org/whisper.cpp/blob/master/LICENSE`).
- **Bangla Pro Q4 (`SayedShaun/bengali-whisper-medium-ggml`, Apache-2.0):** Fine-tuned Bengali Whisper Medium GGML model weights (`https://huggingface.co/SayedShaun/bengali-whisper-medium-ggml`).

Users are advised to review the upstream MIT and Apache-2.0 license terms on Hugging Face before redistributing model binaries in commercial mirrors.

---

## 3. Privacy Distinction: Download vs. Offline Inference

- **Internet Required Only For:** Downloading or re-verifying speech model files in the Language Manager (HTTPS requests strictly to `huggingface.co` / `cdn-lfs*.hf.co`).
- **Zero Internet During Voice Typing:** Once a model is downloaded and verified, all microphone audio capture, resampling, speech inference, and text insertion run **100% locally on your CPU**. No audio leaves your computer.
