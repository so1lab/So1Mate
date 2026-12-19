import unittest
from types import SimpleNamespace
import hand

class MirrorTracking(unittest.TestCase):
    def setUp(self):
        self.pose=[SimpleNamespace(x=.5,y=.3,z=0.,visibility=1.) for _ in range(33)]
        for i,x,y in [(11,240,290),(12,400,290),(13,200,420),(14,440,420),
                      (15,290,350),(16,350,350),(19,305,305),(20,335,305)]:
            self.put(i,x,y)

    def put(self,i,x,y):
        self.pose[i].x=1-x/640
        self.pose[i].y=y/480

    def frame(self):
        return hand.upper_body(self.pose,640,480)

    def test_folded_arms_remain_continuous(self):
        for y in range(305,391):
            self.put(15,290,y)
            self.put(16,350,y)
            e=self.frame()
            self.assertTrue(e['lArm'] and e['rArm'])
            self.assertAlmostEqual(e['lReach'][1],(290-y)/160)
            self.assertAlmostEqual(e['lReach'][0],e['rReach'][0])

    def test_wrist_loss_is_independent(self):
        self.pose[15].visibility=.05
        e=self.frame()
        self.assertNotIn('lReach',e)
        self.assertIn('rReach',e)

    def test_overhead_reach_and_screen_sides(self):
        self.put(13,180,175)
        self.put(14,460,175)
        self.put(15,250,75)
        self.put(16,380,80)
        e=self.frame()
        self.assertGreater(e['lReach'][1],1.25)
        self.assertAlmostEqual(e['rReach'][0],60/160)
        self.assertGreater(e['lReach'][2],0)

    def test_collapsed_shoulders_do_not_send_false_targets(self):
        tracker=hand.MirrorTorso()
        for _ in range(7):
            e=self.frame()
            tracker.update(e,self.pose,640,480)
        self.assertTrue(e['bodyOK'])
        self.put(11,280,290)
        self.put(12,360,290)
        e=self.frame()
        tracker.update(e,self.pose,640,480)
        for side in 'lr':
            self.assertNotIn(side+'Arm',e)
            self.assertNotIn(side+'Reach',e)

if __name__=='__main__':
    unittest.main()
