import os
import uuid

import pytest
from langchain_core.language_models import FakeListChatModel

import app as service
import history
from rag import generate_answer


@pytest.fixture(autouse=True)
def clean_environment(monkeypatch):
    """Every test starts with no key, no database and no shared secret."""
    for name in ("OPENAI_API_KEY", "MONGODB_URI", "ASSISTANT_SHARED_SECRET"):
        monkeypatch.delenv(name, raising=False)
    monkeypatch.setattr(history, "_collection", None)
    monkeypatch.setattr(history, "_unavailable", False)


@pytest.fixture
def client():
    return service.app.test_client()


def ask(client, question, **extra):
    return client.post("/api/assistant/ask", json={"question": question, **extra})


@pytest.mark.parametrize(
    "question, source",
    [
        ("How do ticket statuses work?", "tickets.md"),
        ("I forgot my password, what can I do?", "account-and-password.md"),
        ("Who can see internal notes?", "tickets.md"),
        ("How do I invite my team?", "getting-started.md"),
    ],
)
def test_answers_come_from_the_right_help_file(client, question, source):
    body = ask(client, question).get_json()

    assert body["mode"] == "extractive"
    assert body["citations"][0]["source"] == source
    assert body["history_saved"] is False


def test_help_text_is_not_broken_into_short_lines(client):
    body = ask(client, "How do ticket statuses work?").get_json()

    assert "\n" not in body["answer"]


def test_it_says_so_when_the_help_documents_have_nothing(client):
    body = ask(client, "zebra migration patterns").get_json()

    assert body["mode"] == "no_match"
    assert body["citations"] == []


@pytest.mark.parametrize("question", ["", "   ", "x" * 1001])
def test_bad_questions_are_rejected(client, question):
    assert ask(client, question).status_code == 400


def test_the_shared_secret_is_enforced(client, monkeypatch):
    monkeypatch.setenv("ASSISTANT_SHARED_SECRET", "test-secret")

    refused = ask(client, "ticket statuses")
    allowed = client.post(
        "/api/assistant/ask",
        json={"question": "ticket statuses"},
        headers={"X-Assistant-Secret": "test-secret"},
    )

    assert refused.status_code == 401
    assert allowed.status_code == 200


def test_the_langchain_chain_runs_end_to_end():
    model = FakeListChatModel(responses=["  Open, then In Progress [1].  "])

    answer = generate_answer("ticket statuses", service.index, model=model)

    assert answer == "Open, then In Progress [1]."


def test_a_failing_model_falls_back_to_the_help_text(client, monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "not-a-real-key")

    def fail(*_args, **_kwargs):
        raise RuntimeError("model is down")

    monkeypatch.setattr(service, "generate_answer", fail)
    body = ask(client, "ticket statuses").get_json()

    assert body["mode"] == "extractive"
    assert "warning" in body


@pytest.mark.skipif(not os.environ.get("TEST_MONGODB_URI"), reason="needs MongoDB")
def test_history_is_saved_to_mongodb_with_the_workspace(client, monkeypatch):
    database = f"test_{uuid.uuid4().hex}"
    monkeypatch.setenv("MONGODB_URI", os.environ["TEST_MONGODB_URI"])
    monkeypatch.setenv("MONGODB_DB", database)

    body = ask(client, "ticket statuses", tenant_id=7, user_id=42).get_json()

    collection = history._get_collection()
    saved = collection.find_one({"question": "ticket statuses"})
    collection.database.client.drop_database(database)
    assert body["history_saved"] is True
    assert (saved["tenant_id"], saved["user_id"]) == (7, 42)
