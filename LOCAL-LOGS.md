# Optional local usage integration (JSONL)
No native Codex/ChatGPT session database is scanned. After installation the provider balance is independent of local calls; no log directory is selected. In Account management, choose a directory only if you trust its contents. Disconnect the directory there at any time. The widget reads only top-level *.jsonl files in that directory and watches file changes; it never writes to the selected directory. The log bridge is not an automatic adapter for arbitrary Codex or DeepSeek clients.
 
Each JSONL line is a complete UTF-8 object. Writers append lines and should assign unique file names per session (e.g. example-001.jsonl). Timestamps are ISO 8601 with offset. Omit message text if you do not want it viewable. No keys, authorization headers, reasoning content or private credentials should be written. Fields:
- thread.started: thread_id, optional project, timestamp
- user_message: timestamp, optional text (starts an observed call)
- usage: timestamp, usage object with input_tokens, output_tokens, total_tokens, actual returned counts only (omit missing values, not zero)
- turn.completed: timestamp (ends call; no usage means unknown)
- status: timestamp, status such as completed, failed, timeout or cancelled (ends activity)
- public_summary: task, result (optional supplied human-readable summary, not hidden reasoning)
- assistant_message: text (optional public output).
The running indicator expires after 180 seconds if completion is not observed; it is a bounded indicator, not proof that the request is still executing. Local token totals reflect only the selected logs, not official billing. project-progress.json can be supplied separately in the application directory with title and steps [{name,status}] where status is complete, running, pending or blocked. No file is synthesized automatically.
 
See example-session.jsonl for a synthetic completed session. Do not copy it into a real user's logging directory as actual usage.