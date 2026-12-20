#!/usr/bin/env python3
"""Tags the words of translations.json with the topics of topics.json (LAN-62).

A local Ollama model gets batches of words and the list of topics with their descriptions, and answers which topics
(0-3) every word is for. The answers are cached in tools/.topic-tagging-cache.json (ignored by git), so a stopped run
continues and only the new words are sent. wordTopics.json is rebuilt from the cache and the overrides:

    python3 tools/tag_word_topics.py                  tag the words that are not in the cache, write wordTopics.json
    python3 tools/tag_word_topics.py --topic cafe     tag all the words again, after adding or editing a topic
    python3 tools/tag_word_topics.py --rebuild        only rebuild wordTopics.json (after editing the overrides)
    python3 tools/tag_word_topics.py --limit 40       tag only the first 40 untagged words (a trial)

tools/wordTopicOverrides.json is {"<wordId>": ["topic_key", ...]} and wins over the model; an empty list means "no
topics". Edit it by hand to fix a word, the next run keeps the fix.
"""
import argparse, json, os, sys, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "src", "Laraue.Apps.LearnLanguage.DataAccess")
CACHE = os.path.join(ROOT, "tools", ".topic-tagging-cache.json")
OVERRIDES = os.path.join(ROOT, "tools", "wordTopicOverrides.json")
OUT = os.path.join(DATA, "wordTopics.json")
OLLAMA = os.environ.get("OLLAMA_URL", "http://localhost:11434")
MODEL = os.environ.get("OLLAMA_MODEL", "gemma3:12b")
BATCH = 25
MAX_TOPICS = 3


def load(path, default):
    if not os.path.exists(path):
        return default
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)


def save(path, data):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def ask(words, topics):
    keys = [t["name"] for t in topics]
    listing = "\n".join(f'- {t["name"]}: {t["description"]}' for t in topics)
    items = "\n".join(
        f'{w["id"]}. {w["word"]} ({w["partOfSpeech"]}): {w.get("meaning") or ""}' for w in words)
    prompt = f"""You help to build a vocabulary trainer for travellers and people who live abroad. The trainer has topics, each is a real-life situation in which a person needs words:

{listing}

For every word below choose the topics (at most {MAX_TOPICS}) in which a person will really USE this word in that situation. Be strict: the word must be typical for the situation, not just loosely related. Abstract, academic and rare words that belong to no situation get an empty list.

Words:
{items}

Answer with JSON: a list with one object per word, {{"id": <word id>, "topics": [<topic keys>]}}."""
    schema = {
        "type": "array",
        "items": {
            "type": "object",
            "properties": {
                "id": {"type": "integer"},
                "topics": {"type": "array", "maxItems": MAX_TOPICS, "items": {"type": "string", "enum": keys}},
            },
            "required": ["id", "topics"],
        },
    }
    body = json.dumps({"model": MODEL, "prompt": prompt, "stream": False, "format": schema,
                       "options": {"temperature": 0}}).encode()
    req = urllib.request.Request(f"{OLLAMA}/api/generate", body, {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=1800) as r:
        answer = json.loads(json.load(r)["response"])
    return {a["id"]: list(dict.fromkeys(a["topics"]))[:MAX_TOPICS] for a in answer}


def rebuild(words, topics, cache, overrides):
    keys = {t["name"] for t in topics}
    result = []
    for w in words:
        wid = str(w["id"])
        chosen = overrides.get(wid, cache.get(wid))
        if not chosen:
            continue
        unknown = [k for k in chosen if k not in keys]
        if unknown:
            sys.exit(f"Word {wid} has unknown topics {unknown}")
        result.append({"wordId": w["id"], "topics": chosen})
    save(OUT, result)
    print(f"wordTopics.json: {len(result)} of {len(words)} words have topics")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--topic", help="forget the cached answers and tag all words again (use after adding or editing a topic)")
    p.add_argument("--rebuild", action="store_true")
    p.add_argument("--limit", type=int)
    args = p.parse_args()

    words = load(os.path.join(DATA, "translations.json"), [])
    topics = load(os.path.join(DATA, "topics.json"), [])
    topics = [t for t in topics if t.get("enabled", True)]
    cache = load(CACHE, {})
    overrides = {k: v for k, v in load(OVERRIDES, {}).items()}

    if args.topic:
        if args.topic not in {t["name"] for t in topics}:
            sys.exit(f"Unknown topic {args.topic}")
        cache = {}  # a new topic can belong to any word, all answers are asked again
        save(CACHE, cache)

    if not args.rebuild:
        todo = [w for w in words if str(w["id"]) not in cache]
        if args.limit:
            todo = todo[:args.limit]
        for i in range(0, len(todo), BATCH):
            batch = todo[i:i + BATCH]
            answers = ask(batch, topics)
            for w in batch:
                cache[str(w["id"])] = answers.get(w["id"], [])
            save(CACHE, cache)
            print(f"{min(i + BATCH, len(todo))}/{len(todo)}", flush=True)

    rebuild(words, topics, cache, overrides)


if __name__ == "__main__":
    main()
