# Speech Model Licenses & Redistribution Policy

Universal Voice Typing **does not bundle** large speech recognition model weights inside the application repository or installer. Instead, models are downloaded on-demand by the user through the **Language Manager** from official open-source repositories, verified via cryptographic checksums (`SHA-256` / `SHA-1`), and stored in the user's local application data folder (`%LocalAppData%\UniversalVoiceTyping\Models`).

---

## 1. Shared Multilingual Model Architecture

All four initial languages—**Bengali (`bn`)**, **Arabic (`ar`)**, **English (`en`)**, and **Urdu (`ur`)**—are supported by a **single shared multilingual OpenAI Whisper GGML model file**. You do **not** need four separate model downloads.

| Model ID | Filename | Download Size | License | Source | SHA-256 / SHA-1 Verification |
|---|---|---|---|---|---|
| `whisper-tiny` | `ggml-tiny.bin` | 77,691,713 bytes (~74.1 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-1: `bd577a113a864445d4c299885e0cb97d4ba92b5f` |
| `whisper-base` | `ggml-base.bin` | 147,951,465 bytes (~141.1 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe` |
| `whisper-small` | `ggml-small.bin` | 487,601,967 bytes (~465.0 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b` |
| `whisper-large-v3-turbo-q5` | `ggml-large-v3-turbo-q5_0.bin` | 574,041,195 bytes (~547.4 MiB) | MIT | `huggingface.co/ggerganov/whisper.cpp` | SHA-256: `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2` |

---

## 2. OpenAI Whisper & `whisper.cpp` Model Weights License (MIT)

The OpenAI Whisper model weights and their GGML conversions distributed via `ggerganov/whisper.cpp` are licensed under the **MIT License**:

- **Whisper Original Repository:** Copyright (c) 2022 OpenAI (`https://github.com/openai/whisper/blob/main/LICENSE`)
- **whisper.cpp GGML Weights:** Copyright (c) 2023–2026 Georgi Gerganov and contributors (`https://github.com/ggml-org/whisper.cpp/blob/master/LICENSE`)

Users are advised to review the upstream MIT license terms on Hugging Face before redistributing model binaries in commercial mirrors.

---

## 3. Privacy Distinction: Download vs. Offline Inference

- **Internet Required Only For:** Downloading or re-verifying speech model files in the Language Manager (HTTPS requests strictly to `huggingface.co` / `cdn-lfs*.hf.co`).
- **Zero Internet During Voice Typing:** Once a model is downloaded and verified, all microphone audio capture, resampling, speech inference, and text insertion run **100% locally on your CPU**. No audio leaves your computer.
