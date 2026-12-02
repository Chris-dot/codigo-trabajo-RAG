"""Reference token ids and embeddings for intfloat/multilingual-e5-small, from Hugging Face's own code.

The C# embedder (Rag.Infrastructure.Embeddings) re-implements tokenization and pooling, so
tests/Rag.ModelTests compares its output against this file. Runs the same ONNX model with
onnxruntime, so the check isolates tokenization and pooling.

Usage:
    pip install "transformers[sentencepiece]" onnxruntime numpy
    python tools/embedding_reference.py <model-dir> <output.json>

<model-dir> holds model.onnx and sentencepiece.bpe.model (scripts/download-model.sh).
"""

import json
import sys

import numpy as np
import onnxruntime as ort
from transformers import XLMRobertaTokenizerFast

TOKENIZER_REPO = "intfloat/multilingual-e5-small"
MAX_TOKENS = 512

LONG_ARTICLE = " ".join(
    ["El empleador deberá pagar la indemnización correspondiente al trabajador despedido."] * 80
)

TEXTS = [
    "query: ¿Cuántos días de vacaciones me corresponden al año?",
    "passage: Código del Trabajo, Art. 67 (Libro I, Título I, Capítulo VII)\nLos trabajadores con más de un año "
    "de servicio tendrán derecho a un feriado anual de quince días hábiles, con remuneración íntegra.",
    "passage: Art. 152 quáter O bis.- El empleador deberá ofrecer a la persona trabajadora…",
    "query: ¿Qué es el finiquito y cuándo se firma? Ñandú, pingüino, “comillas” y 50% de recargo.",
    "passage: Artículo 145-A.- El presente Capítulo regula la relación de trabajo de artes y espectáculos.",
    "query: hola",
    "passage:    espacios   múltiples\tcon\ttabulaciones\ny saltos de línea  ",
    "passage: " + LONG_ARTICLE,  # longer than 512 tokens: checks truncation
]


def main(model_dir: str, output_path: str) -> None:
    tokenizer = XLMRobertaTokenizerFast.from_pretrained(TOKENIZER_REPO)
    session = ort.InferenceSession(f"{model_dir}/model.onnx", providers=["CPUExecutionProvider"])
    input_names = {i.name for i in session.get_inputs()}

    cases = []
    for text in TEXTS:
        encoded = tokenizer(text, max_length=MAX_TOKENS, truncation=True, return_tensors="np")
        feed = {
            "input_ids": encoded["input_ids"].astype(np.int64),
            "attention_mask": encoded["attention_mask"].astype(np.int64),
        }
        if "token_type_ids" in input_names:
            feed["token_type_ids"] = np.zeros_like(feed["input_ids"])

        hidden = session.run(None, feed)[0][0]  # [sequence, dimensions]
        mask = feed["attention_mask"][0][:, None].astype(np.float32)
        pooled = (hidden * mask).sum(axis=0) / mask.sum()
        pooled = pooled / np.linalg.norm(pooled)

        cases.append(
            {
                "text": text,
                "inputIds": encoded["input_ids"][0].tolist(),
                "embedding": [float(x) for x in pooled],
            }
        )

    with open(output_path, "w", encoding="utf-8") as f:
        json.dump(cases, f, ensure_ascii=False)
    print(f"Wrote {len(cases)} reference cases to {output_path}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
