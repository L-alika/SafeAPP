import hashlib
import hmac
import importlib.util
import json
import pathlib
import threading
import unittest
from http.client import HTTPConnection
from unittest.mock import patch

spec=importlib.util.spec_from_file_location("agent", pathlib.Path(__file__).with_name("inspection-agent.py"))
agent=importlib.util.module_from_spec(spec)
spec.loader.exec_module(agent)
TOKEN="x"*40
class Tests(unittest.TestCase):
    def test_locally_safe_defaults(self):
        self.assertEqual(agent.settings({"INSPECTION_AGENT_TOKEN":TOKEN})[:2],("127.0.0.1",8766))
        with self.assertRaises(ValueError):
            agent.settings({"INSPECTION_AGENT_TOKEN":TOKEN,"INSPECTION_BIND":"192.168.2.8"})
        with self.assertRaises(ValueError):
            agent.settings({"INSPECTION_AGENT_TOKEN":TOKEN,"INSPECTION_BIND":"0.0.0.0"})
        with self.assertRaises(ValueError):
            agent.settings({"INSPECTION_AGENT_TOKEN":"weak"})
    def test_cpu_memory_and_unreadable_disk(self):
        from unittest.mock import mock_open
        mem="MemTotal: 1000 kB\nMemAvailable: 400 kB\n"
        cpu="cpu  2 3 4 50 10 7 8 9 0 0\n"
        with patch("builtins.open",side_effect=lambda name,**opts: mock_open(read_data=cpu if name.endswith("stat") else mem)()):
            self.assertEqual(agent.cpu_times(),(60,93))
            self.assertEqual(agent.memory_usage(),60)
        with patch.object(agent.os,"statvfs",side_effect=OSError,create=True):
            self.assertTrue(agent.disk_usage("/tmp")["unavailable"])
    def test_disconnected_mount_never_counts_root_volume(self):
        with patch.object(agent.os, "statvfs", create=True) as stat:
            self.assertTrue(agent.disk_usage("/data", {"/"})["unavailable"])
            stat.assert_not_called()
        with patch("builtins.open", unittest.mock.mock_open(read_data="25 24 0:1 / /data\\040volume rw - ext4 /dev/a rw\n")):
            self.assertEqual(agent.mounted_paths(), {"/data volume"})
    def test_real_http_loopback_read_only(self):
        metrics={"cpu":2,"memory":4,"uptime":10,"disks":[{"path":"/","unavailable":True}]}
        with patch.object(agent,"sample",return_value=metrics):
            with agent.HTTPServer(("127.0.0.1",0),agent.handler({"inspection.test"},TOKEN,["/"])) as srv:
                t=threading.Thread(target=srv.serve_forever,daemon=True);t.start()
                try:
                    def request(method="GET",path="/metrics",headers=None):
                        conn=HTTPConnection("127.0.0.1",srv.server_port,timeout=3)
                        conn.request(method,path,headers=headers or {"Host":"inspection.test"})
                        response=conn.getresponse()
                        data=(response.status,response.read())
                        conn.close()
                        return data
                    self.assertEqual(request()[0],401)
                    self.assertEqual(request(headers={"Host":"unknown.test","Authorization":"Bearer "+TOKEN})[0],403)
                    headers={"Host":"inspection.test","Authorization":"Bearer "+TOKEN}
                    self.assertEqual(request(method="POST",headers=headers)[0],405)
                    self.assertEqual(request(path="/metrics?different",headers=headers)[0],404)
                    self.assertEqual(json.loads(request(headers=headers)[1]),metrics)
                finally:
                    srv.shutdown();t.join()
    def test_feishu_independent_test_vector(self):
        import base64
        value=base64.b64encode(hmac.new(b"1\ntest-key",b"",hashlib.sha256).digest()).decode()
        self.assertEqual(value,"9UQbEvAZod4COWFscXPwL+veYpXUu5/RlXfzRvCJpLw=")
if __name__=="__main__":
    unittest.main()
