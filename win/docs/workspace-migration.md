# Workspace migration (2026-10-16)

Target: D:/Code/codex/codex-work/New project 14. All 34,371 files were copied and SHA-256 compared successfully (20,736,041,138 bytes), including Git metadata, ignored artifacts, and other tasks’ uncommitted files. The root HANDOFF.md records the manual switch and remaining cleanup.

The old C:/Users/jacky/Documents/ChatGPT/New project 14 directory remains a real directory: the current session prevented an automatic switch, and no junction was installed. Its Git metadata was restored and Git status verified after the failed switch. Open the D drive project for subsequent work; do not edit both copies concurrently. Before deleting the C drive copy, audit old absolute references and other active sessions, then either establish a compatibility junction or update those references.

The server scripts committed alongside this record are historical one-off patches, not an ordered deployment pipeline. They depend on their original server state and backups; do not replay them against the current site. The current registration contract and deployed revision are documented in portal-registration-verification.md; simplify-email-verification.py describes the superseded flow. No server deployment or client installation is part of this move.
