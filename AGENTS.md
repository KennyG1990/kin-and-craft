<!-- github-decision-privacy:start -->
## GitHub privacy and decision records

Apply this rule to public and private repositories, including files, commits, issues, pull requests, reviews, comments, boards, wikis, releases, logs and attachments.

- Keep conversations private. Never quote the user, attribute remarks to them, retell a chat, or publish prompts, transcripts, chat links, session IDs or screenshots of conversations. This also applies when a template asks for the original request.
- Write the decision in your own words. Give the goal, why the approach was chosen, scope, constraints, tradeoffs and how to verify it. Include open questions and the next action when relevant. Distinguish confirmed decisions from proposals. Preserve technical credit and permission limits.
- Use repository-relative paths, environment variables or generic placeholders. Omit local directories, usernames, hostnames, private addresses, machine-specific setup and secrets. Reference a safe project artifact for evidence.
- Before publishing, inspect the full diff, commit message, outgoing text and attachments. Redact private details or keep the affected material local. Publish only the context needed to continue the work.
<!-- github-decision-privacy:end -->

# Working on vs-villagers

Read [workflow v4](WORKFLOW.md) and the [project adapter](PROJECT-ADAPTER.md) before work and on resume.
Use the [project](https://github.com/users/KennyG1990/projects/66) for claims, evidence and handoffs.
Use Projects for draft cards. Supply your identity on every ghboard call. Start with `python ghboard.py list --awaiting Codex --as Codex` for Codex.
Keep each spec, task, bug and review separate. No shared progress log.

Edit the mod in Villagers. Treat vs-live as a separate editor with its own board, locks and source.
File editor limitations there with reproductions. Describe Society Sim gaps with portable inputs,
outputs and counterexamples on its own board. Never silently replace the simulation or invent world effects.
