# Working on Attack on Crateris

## Keep the handoff current

Work moves between computers, so `docs/handoff.md` says where things stand. Read it at the start of a session. Update it and commit it with the work whenever a step ends: a plan item built, a review's findings fixed, a decision made or asked of the owner, or the session stopping. It holds only what's open and the next step (the plans' Progress sections and git hold the history): the branch and whether everything is pushed, the last checks' results, open items with where they are, decisions waiting on the owner, the next step, and the working agreements and setup notes a fresh session needs. Drop items once they're done.

## Review before reporting complete

Before reporting any piece of work as complete (a plan item, a fix, a review's findings), have a subagent review it first:

1. Commit the work, then start a subagent to review that commit's diff for correctness bugs, gaps against the plan or the request, missing tests, and docs that no longer match the code.
2. Fix what it finds that holds up, or say why a finding doesn't, and run the tests the fixes touch again (targeted: see *Project rules*).
3. The fixes are work too: commit them and have a fresh subagent review that commit the same way. Repeat until a review finds nothing that holds up (if rounds keep finding things after five, stop and tell the user rather than looping on).
4. Only then report the work complete, saying what each round found and what was done about it.

## Write idiomatic English

For everything people read: documents, the README, release notes, the game's own text, code comments and commit messages (the owner, 2026-12-31).

- **Use the verb that normally goes with the noun.** A password is *sent*, *entered* or *revealed*, not "said"; a setting is *changed*; a server *receives*, *stores* or *forwards* data.
- **Don't write about software as if it talked or listened.** "Is said to it", "is told", "asks" and "knows" are for people. An established technical use is fine ("the client requests the list").
- **Name who does what.** Prefer the active voice, and repeat the noun when "it" could mean more than one thing or its noun is more than a sentence back.
- **Use the usual technical word where there is one** (salt, token, hash, default, public key), with a short explanation if players will read it, not a homemade paraphrase ("what the password is stretched with").
- **Headings say what the section is for,** in words that make sense without having read it: "Set the game to use your server", not "Telling the game".

Bad: "A game's password isn't said to it." Good: "A game's password is never sent to the server."

Before committing text, reread it as someone new to the project, and rewrite any sentence you wouldn't find in a well-edited manual. Older text that breaks this rule is fixed when it's next edited.

## Project rules

- The UQM content package and its add-ons must never be committed to the repository.
- Tests that need the content read it from `CRATERIS_CONTENT`, and those that need the official 3DO add-ons read them from `CRATERIS_VOICE` (`uqm-0.8.0-voice.uqm`) and `CRATERIS_MUSIC` (`uqm-0.8.0-3domusic.uqm`); without them they're skipped, so set all three when checking work.
- Tests are grouped by topic (`tests/topics.json`, a `[Trait("Topic", ...)]` on each test class). While working, run the topics a change can affect with `python3 tools/run_tests.py --changed`; during review rounds run only targeted tests: the topics or test classes the fixes touch (`--changed`, or `dotnet test --filter`), and `tools/test_network.py` only if the fixes change the network flow it covers. Run the full set (every topic, `python3 tools/run_tests.py`, and `tools/test_network.py`) once a large item (M or larger in its plan) is complete, before reporting it; smaller items are covered by the next full run (the owner, 2026-12-13). A new test class needs a topic (`TopicTests` checks). `--changed` reads `tests/topic-map.json`; a file it doesn't know runs every topic, and a file changed since the map was made counts as changed. When the map has fallen behind, remake it (`CRATERIS_CONTENT=... CRATERIS_VOICE=... CRATERIS_MUSIC=... python3 tools/run_tests.py --map`) and commit it with the change.
