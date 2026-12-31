"""Retrieval over the markdown knowledge base, plus the LangChain chain.

Design, honestly stated:

- Chunking is by markdown ``##`` heading, so every chunk is one help
  topic and citations can name the exact section an answer came from.
- Retrieval is TF-IDF cosine similarity implemented with the standard
  library only. That keeps the service runnable with no embedding API
  key and no vector database, at the cost of keyword-style matching
  (no semantic understanding of synonyms). It is exposed to LangChain
  as a ``BaseRetriever`` so the answering chain is a normal LangChain
  RAG chain: retriever -> prompt -> chat model -> text.
- Answer generation needs ``OPENAI_API_KEY``. Without a key the service
  still answers in "extractive" mode: it returns the best-matching help
  section verbatim with citations instead of inventing generated text.
"""

from __future__ import annotations

import math
import os
import re
from collections import Counter
from dataclasses import dataclass
from pathlib import Path

TOKEN_PATTERN = re.compile(r"[a-z0-9]+")
STOP_WORDS = {
    "a", "an", "and", "are", "as", "at", "be", "by", "can", "do", "does",
    "for", "from", "how", "i", "in", "is", "it", "me", "my", "of", "on",
    "or", "the", "to", "what", "when", "where", "why", "with", "you",
    "your",
}

# Below this cosine score a chunk is treated as "not about the question".
MIN_SCORE = 0.05


def tokenize(text: str) -> list[str]:
    return [
        token
        for token in TOKEN_PATTERN.findall(text.lower())
        if token not in STOP_WORDS and len(token) > 1
    ]


@dataclass
class Chunk:
    source: str  # file name, e.g. "tickets.md"
    heading: str  # section heading, e.g. "Ticket statuses"
    text: str

    def citation(self, index: int, score: float) -> dict:
        snippet = " ".join(self.text.split())
        if len(snippet) > 240:
            snippet = snippet[:237].rstrip() + "..."
        return {
            "index": index,
            "source": self.source,
            "heading": self.heading,
            "snippet": snippet,
            "score": round(score, 4),
        }


def load_chunks(knowledge_base_dir: Path) -> list[Chunk]:
    """Split every markdown file into one chunk per ``##`` section."""
    chunks: list[Chunk] = []
    for path in sorted(knowledge_base_dir.glob("*.md")):
        title = path.stem.replace("-", " ").title()
        heading = title
        lines: list[str] = []

        def flush() -> None:
            # Join lines that were only wrapped to keep the file readable,
            # keeping blank lines between paragraphs.
            text = re.sub(r"(?<!\n)\n(?!\n)", " ", "\n".join(lines).strip())
            if text:
                chunks.append(Chunk(source=path.name, heading=heading, text=text))

        for line in path.read_text(encoding="utf-8").splitlines():
            if line.startswith("# "):
                title = line[2:].strip()
                heading = title
            elif line.startswith("## "):
                flush()
                heading = line[3:].strip()
                lines = []
            else:
                lines.append(line)
        flush()
    return chunks


class TfidfIndex:
    """Small in-memory TF-IDF index over the help chunks."""

    def __init__(self, chunks: list[Chunk]) -> None:
        self.chunks = chunks
        document_frequency: Counter[str] = Counter()
        term_counts: list[Counter[str]] = []
        for chunk in chunks:
            # Headings carry the topic, so count them twice.
            counts = Counter(tokenize(f"{chunk.heading} {chunk.heading} {chunk.text}"))
            term_counts.append(counts)
            document_frequency.update(counts.keys())

        total = max(len(chunks), 1)
        self._idf = {
            term: math.log((total + 1) / (count + 1)) + 1.0
            for term, count in document_frequency.items()
        }
        self._vectors = [self._vectorize(counts) for counts in term_counts]

    def _vectorize(self, counts: Counter[str]) -> dict[str, float]:
        vector = {
            term: (1.0 + math.log(count)) * self._idf.get(term, 1.0)
            for term, count in counts.items()
        }
        norm = math.sqrt(sum(value * value for value in vector.values()))
        if norm == 0:
            return {}
        return {term: value / norm for term, value in vector.items()}

    def search(self, question: str, top_k: int = 3) -> list[tuple[Chunk, float]]:
        query = self._vectorize(Counter(tokenize(question)))
        if not query:
            return []
        scored = []
        for chunk, vector in zip(self.chunks, self._vectors):
            score = sum(weight * vector.get(term, 0.0) for term, weight in query.items())
            if score >= MIN_SCORE:
                scored.append((chunk, score))
        scored.sort(key=lambda item: item[1], reverse=True)
        return scored[:top_k]


def build_langchain_retriever(index: TfidfIndex, top_k: int = 3):
    """Wrap the TF-IDF index as a LangChain retriever (lazy import).

    LangChain is only needed for generated answers, so it is imported
    here rather than at module load: the extractive fallback runs with
    Flask alone.
    """
    from langchain_core.documents import Document
    from langchain_core.retrievers import BaseRetriever
    from pydantic import ConfigDict

    class KnowledgeBaseRetriever(BaseRetriever):
        model_config = ConfigDict(arbitrary_types_allowed=True)

        index: TfidfIndex
        top_k: int = 3

        def _get_relevant_documents(self, query, *, run_manager=None):
            return [
                Document(
                    page_content=chunk.text,
                    metadata={"source": chunk.source, "heading": chunk.heading},
                )
                for chunk, _score in self.index.search(query, self.top_k)
            ]

    return KnowledgeBaseRetriever(index=index, top_k=top_k)


def format_sections(documents) -> str:
    """Number the sections the same way the API numbers its citations."""
    return "\n\n".join(
        f"[{i}] {doc.metadata['heading']} ({doc.metadata['source']})\n{doc.page_content}"
        for i, doc in enumerate(documents, start=1)
    )


def generate_answer(question: str, index: TfidfIndex, top_k: int = 3, model=None) -> str:
    """Run the LangChain RAG chain: retriever -> prompt -> model -> text.

    Needs OPENAI_API_KEY unless a chat model is passed in (the tests pass
    a fake one). The prompt pins the model to the retrieved sections.
    """
    from langchain_core.output_parsers import StrOutputParser
    from langchain_core.prompts import ChatPromptTemplate
    from langchain_core.runnables import RunnableLambda, RunnablePassthrough

    if model is None:
        from langchain_openai import ChatOpenAI

        model = ChatOpenAI(
            model=os.environ.get("OPENAI_MODEL", "gpt-4o-mini"),
            temperature=0,
        )

    prompt = ChatPromptTemplate.from_messages(
        [
            (
                "system",
                "You are the SupportDesk AI help assistant. Answer using "
                "only the numbered help sections below. Cite the section "
                "numbers you used like [1]. If the sections do not answer "
                "the question, say so plainly and suggest raising a "
                "ticket. Never invent features, prices or policies.\n\n"
                "{context}",
            ),
            ("human", "{question}"),
        ]
    )
    retriever = build_langchain_retriever(index, top_k)
    chain = (
        {
            "context": retriever | RunnableLambda(format_sections),
            "question": RunnablePassthrough(),
        }
        | prompt
        | model
        | StrOutputParser()
    )
    return chain.invoke(question).strip()
