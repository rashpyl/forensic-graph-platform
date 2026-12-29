"""Similarity of event descriptions: TF-IDF and cosine.

A word that occurs in few descriptions (``octavia``, a plate fragment ``m68``, a serial
``7f3k``, ``wi-fi``) weighs more than one that occurs in many (``victim``, ``reported``).
Tokens are lower-case runs of letters, digits, ``-`` and ``'`` that contain at least one
letter and are at least two characters long, so times (``01:42``), amounts and house
numbers are left out while plates and serial numbers stay. English stop words are dropped.
"""

from __future__ import annotations

import re
from collections.abc import Iterator, Sequence

import numpy as np
from sklearn.feature_extraction.text import ENGLISH_STOP_WORDS, TfidfVectorizer

_TOKEN = re.compile(r"[a-z0-9\u00c0-\u024f][a-z0-9\u00c0-\u024f'-]*")


def tokens(text: str) -> list[str]:
    out = []
    for token in _TOKEN.findall(text.lower()):
        token = token.strip("'-")
        if len(token) >= 2 and any(ch.isalpha() for ch in token) and token not in ENGLISH_STOP_WORDS:
            out.append(token)
    return out


def _top(values: np.ndarray, k: int) -> np.ndarray:
    k = min(k, len(values))
    top = np.argpartition(-values, k - 1)[:k]
    return top[np.argsort(-values[top], kind="mergesort")]


class TextIndex:
    """TF-IDF vectors of the descriptions, in the order given."""

    def __init__(self, descriptions: Sequence[str]) -> None:
        self.vectorizer = TfidfVectorizer(tokenizer=tokens, lowercase=False, token_pattern=None, sublinear_tf=True)
        self.matrix = self.vectorizer.fit_transform(list(descriptions)).tocsr()
        self.terms = np.asarray(self.vectorizer.get_feature_names_out())
        self.idf = self.vectorizer.idf_
        self.document_frequency = np.asarray((self.matrix > 0).sum(axis=0)).ravel()

    def cosine(self, rows_a: np.ndarray, rows_b: np.ndarray) -> np.ndarray:
        """Cosine of each pair of rows (the vectors are L2-normalised)."""
        a, b = self.matrix[rows_a], self.matrix[rows_b]
        return np.asarray(a.multiply(b).sum(axis=1)).ravel()

    def nearest(
        self, k: int, groups: np.ndarray | None = None, chunk: int = 1000
    ) -> Iterator[tuple[int, np.ndarray, np.ndarray]]:
        """Per row: the ``k`` most similar other rows and their cosines, best first.

        With ``groups`` (e.g. event types): the ``k`` most similar rows of the same group
        and, separately, the ``k`` most similar rows of other groups.
        """
        n = self.matrix.shape[0]
        transposed = self.matrix.T.tocsc()
        for start in range(0, n, chunk):
            block = (self.matrix[start : start + chunk] @ transposed).toarray()
            for offset, sims in enumerate(block):
                row = start + offset
                sims[row] = -np.inf
                if groups is None:
                    top = _top(sims, k)
                else:
                    same = groups == groups[row]
                    top = np.concatenate([_top(np.where(same, sims, -np.inf), k), _top(np.where(same, -np.inf, sims), k)])
                    top = top[np.isfinite(sims[top])]
                    top = top[np.argsort(-sims[top], kind="mergesort")]
                yield row, top, sims[top]

    def rare_shared(self, rows_a: np.ndarray, rows_b: np.ndarray, max_df: int) -> np.ndarray:
        """Number of words in both descriptions that occur in at most ``max_df`` descriptions."""
        rare = (self.document_frequency <= max_df).astype(float)
        a = (self.matrix[rows_a] > 0).multiply(rare)
        b = self.matrix[rows_b] > 0
        return np.asarray(a.multiply(b).sum(axis=1)).ravel()

    def shared_terms(self, row_a: int, row_b: int, n: int = 4, max_df: int | None = None) -> list[str]:
        """Words in both descriptions, rarest first; with ``max_df`` only words in at most that many descriptions."""
        a = set(self.matrix[row_a].indices)
        both = [i for i in self.matrix[row_b].indices if i in a and (max_df is None or self.document_frequency[i] <= max_df)]
        both.sort(key=lambda i: (-self.idf[i], self.terms[i]))
        return [str(self.terms[i]) for i in both[:n]]
