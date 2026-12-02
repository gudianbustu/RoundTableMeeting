"""Run with python -B Server/Tests/test_codex_wake.py."""
import importlib.util
import unittest
from pathlib import Path
from unittest.mock import Mock, patch
from uuid import uuid4

script = Path(__file__).resolve().parents[1] / "RoundTableMeeting/AgentCollaboration/codex-wake.py"
spec = importlib.util.spec_from_file_location("codex_wake", script)
wake = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wake)


class CodexWakeTests(unittest.TestCase):
    def setUp(self):
        self.bridge = wake.Bridge("https://example.test/base")
        self.room = "r" * 22
        self.session = str(uuid4())
        self.args = {"session": self.session, "response": {"content": [{"type": "text", "text":
            wake.json.dumps({"state": "joined", "room": self.room, "wakeSite": self.bridge.site + "/"})}]}}

    def status(self):
        return self.bridge.call("status", {"room": self.room})["state"]

    def test_binding_requires_a_valid_inbox_and_a_trusted_hook_call(self):
        self.assertEqual("unbound", self.status())
        with patch.object(wake.shutil, "which", return_value="codex"), patch.object(wake, "poll", side_effect=OSError):
            with self.assertRaises(OSError):
                self.bridge.call("bind", self.args)
        self.assertEqual("unbound", self.status())
        with patch.object(wake.shutil, "which", return_value="codex"), patch.object(wake, "poll", return_value=None), patch.object(wake.threading.Thread, "start") as start:
            self.bridge.call("bind", self.args)
            self.bridge.call("bind", self.args)
            self.assertEqual(1, start.call_count)
            self.assertEqual("bound", self.status())
            self.assertEqual("unbound", self.bridge.call("status", {"room": "x" * 22})["state"])
            self.bridge.call("stop", {"room": self.room})
            self.assertEqual("unbound", self.status())

    def test_queue_targets_bound_thread_and_deduplicates_pending_message(self):
        listener = wake.Listener(self.bridge.site, self.room, self.session, "codex")
        first, second = str(uuid4()), str(uuid4())
        listener.stopped = Mock()
        listener.stopped.is_set.return_value = False
        listener.stopped.wait.return_value = False
        gone = wake.HTTPError("https://example.test", 410, "gone", {}, None)
        with patch.object(wake, "poll", side_effect=[first, second, gone]), patch.object(wake.subprocess, "run") as queue:
            listener.run(first)
        self.assertEqual(2, queue.call_count)
        for call in queue.call_args_list:
            self.assertEqual(["codex", "queue", "--thread", self.session, "--message"], call.args[0][:-1])
            self.assertNotIn(self.room, call.args[0][-1])
        self.assertEqual("ended", listener.state)

    def test_shared_listener_keeps_two_desktop_chats_separate(self):
        other_room = "s" * 22
        other = {"session": str(uuid4()), "response": {"content": [{"type": "text", "text":
            wake.json.dumps({"state": "joined", "room": other_room, "wakeSite": self.bridge.site})}]}}
        with patch.object(wake.shutil, "which", return_value="codex"), patch.object(wake, "poll", return_value=None), patch.object(wake.threading.Thread, "start"):
            self.bridge.call("bind", self.args)
            self.bridge.call("bind", other)
            with self.assertRaisesRegex(ValueError, "room_bound_to_another_session"):
                self.bridge.call("bind", dict(self.args, session=other["session"]))
            self.bridge.call("stop", {"room": other_room})
            self.assertEqual("bound", self.status())


if __name__ == "__main__":
    unittest.main()
