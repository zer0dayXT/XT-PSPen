import unittest
import numpy as np
from device import PTR,paused
from landmarks import local_fit,Anchors
from model import calculate_camera_movement,forward,lookup_table


class LabTests(unittest.TestCase):
    def test_translation_at_target(self):
        x=np.array([[1100,900],[1300,600],[1800,1200],[1900,800],[1600,1300]],float)
        d=np.column_stack((30+.02*(x[:,1]-924),np.full(len(x),-20.)))
        shift,j,error=local_fit(x,d)
        np.testing.assert_allclose(shift,[30,-20],atol=.01)
        np.testing.assert_allclose(forward(dict(shift=shift,jacobian=j),[1480,1124]),[34,-20],atol=.01)
        self.assertIsNone(local_fit(x,d,[50,50]))

    def test_reject_ambiguous_match(self):
        frame=np.zeros((1200,1920),np.uint8)
        frame[590:610,950:970]=np.random.default_rng(42).integers(0,200,(20,20))
        a=Anchors(frame,[PTR])
        frame[590:610,1000:1020]=frame[590:610,950:970]
        self.assertEqual(a.locate(frame)[1][0],0)

    def test_black_frame_cannot_arm(self):
        self.assertFalse(paused(np.zeros((1200,1920,3),np.uint8)))

    def test_no_unknown_extrapolation(self):
        with self.assertRaises(ValueError):
            calculate_camera_movement(1600,924,"unsampled","tilt","rotation","galaxy")
        with self.assertRaises(ValueError):
            calculate_camera_movement(1,1,"unsampled","tilt","rotation")
        self.assertEqual(0,calculate_camera_movement(*PTR,"none","none","none")["duration_ms"])

    def test_replay_measured_setting(self):
        c=calculate_camera_movement(1511,924,"Sol-C","tilt-A","heading-A")
        self.assertEqual(c["stick_x"],.4)
        self.assertEqual(c["stick_y"],0)
        self.assertEqual(c["duration_ms"],100)
        self.assertGreater(c["expected_error_px"],0)
        self.assertTrue(all(c["n"]>=5 for c in lookup_table()))


if __name__=="__main__":
    unittest.main()
