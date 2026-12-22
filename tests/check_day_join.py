"""From vs-live with the isolated simulation home. No game is launched."""
import unittest
from unittest.mock import patch

import in_game_day as day


class JoinReceipt(unittest.TestCase):
    def setUp(self):
        self.initial=dict(world="trial",process=10)
        self.accepted=dict(world="trial",opened=True,joined=True,engineRelaunched=False)
        self.failures=dict(failures=[])
        self.api={"status":self.initial,"failures":self.failures}
        self.saved={}
        for mock in (patch.object(day,"save",self.saved.__setitem__),
                     patch.object(day.h,"api",self.api.__getitem__),
                     patch.object(day,"guard",return_value="trial")):
            mock.start()
            self.addCleanup(mock.stop)

    def test_compile_failure(self):
        self.failures["failures"].append(dict(error="file.cs(1,2): error CS0104"))
        with self.assertRaisesRegex(AssertionError,"Rejected\nfile.*CS0104"):
            day.check_join(dict(opened=False,reason="Rejected"),self.initial)
        self.assertEqual(self.saved["join-failures"],self.failures)

    def test_missing_fields(self):
        for k in self.accepted:
            with self.subTest(field=k),self.assertRaises(AssertionError):
                day.check_join({key:v for key,v in self.accepted.items() if key!=k},self.initial)

    def test_identity(self):
        day.check_join(self.accepted,self.initial)
        for change in (dict(engineRelaunched=True),dict(world="other"),dict(joined=False)):
            with self.subTest(change=change),self.assertRaises(AssertionError):
                day.check_join(self.accepted | change,self.initial)
        self.api["status"]=dict(process=11)
        with self.assertRaisesRegex(AssertionError,"changed the process"):
            day.check_join(self.accepted,self.initial)


if __name__=="__main__":
    unittest.main()
