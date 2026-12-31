"""Optional MongoDB chat history.

History is only stored when ``MONGODB_URI`` is set. Without it the
assistant still answers; the response simply reports
``history_saved: false``. A MongoDB failure never fails the answer.
"""

from __future__ import annotations

import logging
import os
from datetime import datetime, timezone

logger = logging.getLogger(__name__)

_collection = None
_unavailable = False


def _get_collection():
    global _collection, _unavailable
    if _collection is not None or _unavailable:
        return _collection
    uri = os.environ.get("MONGODB_URI")
    if not uri:
        _unavailable = True
        return None
    try:
        from pymongo import MongoClient

        client = MongoClient(uri, serverSelectionTimeoutMS=2000)
        database = client[os.environ.get("MONGODB_DB", "supportdesk_ai")]
        _collection = database["assistant_history"]
    except Exception:  # pymongo missing or bad URI: history stays off.
        logger.exception("MongoDB history disabled")
        _unavailable = True
    return _collection


def save_exchange(
    question: str,
    answer: str,
    mode: str,
    citations: list[dict],
    tenant_id: int | None = None,
    user_id: int | None = None,
) -> bool:
    collection = _get_collection()
    if collection is None:
        return False
    try:
        collection.insert_one(
            {
                "tenant_id": tenant_id,
                "user_id": user_id,
                "question": question,
                "answer": answer,
                "mode": mode,
                "citations": citations,
                "created_at": datetime.now(timezone.utc),
            }
        )
        return True
    except Exception:
        logger.exception("Could not save assistant history to MongoDB")
        return False
