"""Contract checks for the embedded adapter, without starting Studio."""
import json
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest

BRIDGE = (Path(__file__).parents[1] / 'src/KKStudioSocket.Core/Bridge/mmdd_mcp_bridge.py').read_text()


class Camera:
    def __init__(self, name='old', keyframes=None):
        self.FileName = name
        self.cameraKeyFrames = keyframes or []
        self.enable = True
        self.bindCameraId = None
        self.delay = 0
        self.playbackSpeed = 1

    @property
    def KeyframesForExport(self):
        return self.cameraKeyFrames

    @property
    def maxFrameNo(self):
        return max([k.frameNo for k in self.cameraKeyFrames] or [0])

    def createKeyframeFromCurrentCamera(self, frame, curves):
        return types.SimpleNamespace(frameNo=frame)

    def updateKeyframe(self, keyframe):
        self.cameraKeyFrames = [k for k in self.cameraKeyFrames if k.frameNo != keyframe.frameNo] + [keyframe]


class Director:
    def __init__(self):
        self.isPlaying = False
        self.curFrame = 0
        self.totalFrame = self.EndFrame = 600
        self.StartFrame = 0
        self.playFPS = 30
        self.playTimer = 'record'
        self.cameraControllers = [Camera()]
        self.updates = 0

    def refreshTotalFrame(self):
        self.totalFrame = self.EndFrame = max([600] + [c.maxFrameNo for c in self.cameraControllers])

    def stop(self):
        self.isPlaying = False

    def start(self):
        self.isPlaying = True

    def gotoFrame(self, frame):
        if not self.isPlaying:
            self.curFrame = min(frame, self.totalFrame)

    def update(self, force=False):
        self.updates += 1

    def getEnabledMainCamera(self):
        return next((c for c in self.cameraControllers if c.enable), None)

    def addCameraController(self, camera):
        self.cameraControllers.append(camera)

    def loadCameraKeyframes(self, path, keys):
        camera = Camera(path, keys)
        self.addCameraController(camera)
        return camera

    def enableCameraController(self, camera, enabled):
        for c in self.cameraControllers:
            c.enable = c is camera


class BridgeTest(unittest.TestCase):
    def setUp(self):
        self.mmdd = Director()
        self.game = types.SimpleNamespace(gdata=types.SimpleNamespace(mmdd=self.mmdd))
        sys.modules['vngameengine'] = types.SimpleNamespace(vnge_version='42.9', vnge_game=self.game)
        class VmdLib:
            @staticmethod
            def loadVmd(path):
                return ('camera', [], [], [types.SimpleNamespace(frameNo=900)], [])
            @staticmethod
            def saveVmd(path, bone, morph, camera, ik):
                Path(path).write_bytes(b'camera-test')
                return True, 'ok'
        sys.modules['vmdlib'] = types.SimpleNamespace(CameraController=Camera, VmdLib=VmdLib)

    def request(self, command, **kwargs):
        scope = {'mmdd_request_json': json.dumps(dict(command=command, **kwargs)), 'long': int}
        exec(compile(BRIDGE, 'mmdd_mcp_bridge.py', 'exec'), scope)
        return json.loads(scope['mmdd_response_json'])

    def test_motion_import_isolation_and_disable(self):
        from types import SimpleNamespace as Obj
        a, b = [Obj(objctrl=Obj(objectInfo=Obj(dicKey=i))) for i in (7, 8)]
        self.game.scene_get_all_females = lambda: [Obj(as_actor=a)]
        self.game.scene_get_all_males = lambda: [Obj(as_actor=b)]
        self.game.updFuncJob = []
        m = self.mmdd
        m.motionControllers, m.morphControllers = {}, {}
        events = []

        def create(actor):
            def enableAndCheck(game, ctrl):
                ctrl.setEnable(True)
            ctrl = Obj(ociChar=actor.objctrl, Enable=True, delay=0, playbackSpeed=1)
            ctrl.setEnable = lambda value: setattr(ctrl, 'Enable', value)
            ctrl.importBoneKeyframes = lambda path, keys, mode: events.append(('bones', keys, mode))
            ctrl.importIkKeyframes = lambda keys: events.append(('ik', keys))
            self.game.updFuncJob.append((enableAndCheck, ctrl))
            m.motionControllers[actor.objctrl.objectInfo.dicKey] = ctrl
            return ctrl

        m.getMotionController = lambda actor: m.motionControllers.get(actor.objctrl.objectInfo.dicKey)
        m.createMotionController = create
        m.deleteMotionController = lambda ctrl: m.motionControllers.pop(ctrl.ociChar.objectInfo.dicKey)
        m.postProcessForMotionImport = lambda actor: events.append(('post', actor.objctrl.objectInfo.dicKey))
        create(b)
        path = str(Path(__file__).resolve().with_suffix('.vmd'))
        from unittest.mock import patch
        with patch('os.path.isfile', return_value=True):
            self.assertEqual(self.request('load_motion', characterId=7, path=path)['code'], 'INVALID_VMD')
            sys.modules['vmdlib'].VmdLib.loadVmd = staticmethod(lambda _: ('ok', [1], [2], [], [3]))
            self.assertEqual(self.request('load_motion', characterId=7, path=path, enabled=False)['type'], 'success')
            self.assertEqual(self.request('load_motion', characterId=7, path=path)['code'], 'MOTION_EXISTS')
            self.assertEqual(events, [('bones', [1], 'renew'), ('ik', [3]), ('post', 7)])
            self.assertEqual(len(self.game.updFuncJob), 1)
            self.assertFalse(m.getMotionController(a).Enable)
            mp = Obj(importMorphKeyframes=lambda p, keys, mode: events.append(('morph', keys)))
            m.createMorphController = lambda actor: m.morphControllers.setdefault(7, mp)
            m.getMorphController = lambda actor: mp
            self.assertEqual(self.request('load_morph', characterId=7, path=path)['type'], 'success')
            self.assertEqual(events[-1], ('morph', [2]))
        self.assertEqual(self.request('motion_set', characterId=7, speed=0)['code'], 'INVALID_ARGUMENT')
        self.assertEqual(self.request('motion_set', characterId=7, speed=2, delay=15, enabled=True)['type'], 'success')
        self.assertEqual(m.getMotionController(a).delay, 0.5)
        self.assertEqual(m.getMotionController(b).playbackSpeed, 1)
        self.assertEqual(len(self.request('motion_list')['data']['motions']), 2)
        self.assertEqual(self.request('remove_motion', characterId=7)['type'], 'success')
        self.assertEqual(list(m.motionControllers), [8])

    def test_motion_range_and_initialization(self):
        m = self.mmdd
        m.motionControllers, m.morphControllers = {}, {}
        m.setStartFrame = lambda f: setattr(m, 'StartFrame', f)
        m.setEndFrame = lambda f: setattr(m, 'EndFrame', f)
        self.assertEqual(self.request('set_range', startFrame=3, endFrame=601)['code'], 'INVALID_ARGUMENT')
        result = self.request('set_range', startFrame=100, endFrame=120)
        self.assertEqual((result['data']['startFrame'], result['data']['endFrame']), (100, 120))
        m.isPlaying = True
        self.assertEqual(self.request('remove_motion', characterId=7)['code'], 'CONTROL_CONFLICT')
        self.game.gdata.mmdd = None
        for name in ('load_motion', 'load_morph', 'motion_set', 'motion_list', 'remove_motion', 'set_range', 'load_audio', 'prepare_sample'):
            self.assertEqual(self.request(name)['code'], 'MMDD_NOT_INITIALIZED')

    def test_project_requires_initialized_director(self):
        self.game.gdata.mmdd = None
        for name in ('project_status', 'project_save', 'project_load', 'bake_pose'):
            self.assertEqual(self.request(name)['code'], 'MMDD_NOT_INITIALIZED')

    def test_project_save_load_preflight_and_bake_refusal(self):
        from unittest.mock import patch
        events = []
        self.mmdd.isPlaying = False
        self.mmdd.motionControllers = {}
        self.mmdd.saveToScene = lambda slot: events.append('save:' + slot)
        self.mmdd.cleanup = lambda: events.append('clean')
        self.mmdd.loadFromScene = lambda slot: events.append('load:' + slot)
        self.assertEqual(self.request('project_status')['type'], 'success')
        self.assertEqual(self.request('bake_pose', characterId=1, frame=3)['code'], 'BAKE_POSE_UNSUPPORTED')
        obj = object()
        self.game.gdata.mcp_animation_snapshots = {1: {'obj': obj}}
        class Objects(dict):
            def ContainsKey(self, key): return key in self
        objects = Objects({1: obj})
        studio = types.SimpleNamespace(Studio=types.SimpleNamespace(Instance=types.SimpleNamespace(dicObjectCtrl=objects)))
        with patch.dict(sys.modules, {'Studio': studio}):
            self.assertEqual(self.request('project_load')['code'], 'CONTROL_CONFLICT')
            objects.clear()
            self.assertEqual(self.request('project_save')['type'], 'success')
        self.game.gdata.mcp_animation_snapshots.clear()
        module = types.SimpleNamespace(loadFromPNG=lambda *args: None)
        with patch.dict(sys.modules, {'mmddirector': module}):
            self.assertEqual(self.request('project_load')['code'], 'MMDD_PROJECT_MISSING')
            module.loadFromPNG = lambda *args: {'general': {}}
            self.assertEqual(self.request('project_load')['type'], 'success')
        self.assertEqual(events, ['save:save', 'clean', 'load:save'])

    def test_seek_pauses_and_evaluates_same_frame(self):
        self.mmdd.isPlaying = True
        result = self.request('seek', frame=115)
        self.assertEqual(result['data']['frame'], 115)
        self.assertFalse(result['data']['isPlaying'])
        self.request('seek', frame=115)
        self.assertEqual(self.mmdd.updates, 2)

    def test_invalid_seek_does_not_pause_or_clamp(self):
        self.mmdd.isPlaying = True
        for frame in [-1, 601, True, 1.5, None]:
            self.assertEqual(self.request('seek', frame=frame)['type'], 'error')
        self.assertTrue(self.mmdd.isPlaying)
        self.assertEqual(self.mmdd.curFrame, 0)

    def test_loading_retains_tracks_and_activates_new(self):
        with tempfile.TemporaryDirectory() as directory:
            path = os.path.join(directory, 'test.vmd')
            Path(path).touch()
            result = self.request('load_camera', path=path)
        self.assertEqual(result['type'], 'success')
        self.assertEqual(len(self.mmdd.cameraControllers), 2)
        self.assertFalse(self.mmdd.cameraControllers[0].enable)
        self.assertTrue(self.mmdd.cameraControllers[1].enable)
        self.assertEqual(self.mmdd.totalFrame, 900)

    def test_record_replaces_keyframe_and_extends_length(self):
        self.request('record_camera', frame=901)
        self.request('record_camera', frame=901)
        self.assertEqual(len(self.mmdd.cameraControllers[0].cameraKeyFrames), 1)
        self.assertEqual(self.mmdd.totalFrame, 901)
        self.assertEqual(self.mmdd.curFrame, 901)

    def test_export_refuses_overwrite(self):
        self.request('record_camera', frame=115)
        with tempfile.TemporaryDirectory() as directory:
            path = os.path.join(directory, 'new.vmd')
            self.assertEqual(self.request('export_camera', path=path)['type'], 'success')
            self.assertEqual(self.request('export_camera', path=path)['type'], 'error')
            self.assertEqual(Path(path).read_bytes(), b'camera-test')

    def test_missing_runtime_and_wrong_version(self):
        sys.modules['vngameengine'].vnge_game = None
        self.assertEqual(self.request('status')['type'], 'error')
        sys.modules['vngameengine'].vnge_game = self.game
        sys.modules['vngameengine'].vnge_version = '99'
        self.assertEqual(self.request('status')['type'], 'error')

    def test_invalid_camera_index_path_and_unknown_command(self):
        for command, args in [('record_camera', dict(frame=1, cameraIndex=3)),
                              ('record_camera', dict(frame=1, cameraIndex=-1)),
                              ('load_camera', dict(path='relative.vmd')),
                              ('export_camera', dict(path='/missing-folder/out.vmd')),
                              ('eval', dict())]:
            self.assertEqual(self.request(command, **args)['type'], 'error')

    def test_follow_camera_does_not_break_status_or_seek(self):
        follow = types.SimpleNamespace(enable=True, bindCameraId=None)
        self.mmdd.cameraControllers = [follow]
        self.mmdd.refreshTotalFrame = lambda: None
        self.assertEqual(self.request('status')['type'], 'success')
        self.assertEqual(self.request('seek', frame=115)['type'], 'success')
        self.assertEqual(self.request('record_camera', frame=115)['type'], 'error')
        with tempfile.TemporaryDirectory() as directory:
            path = os.path.join(directory, 'follow.vmd')
            self.assertEqual(self.request('export_camera', path=path)['type'], 'error')
            self.assertFalse(os.path.exists(path))

    def test_record_rejects_track_time_adjustments(self):
        camera = self.mmdd.cameraControllers[0]
        camera.delay = 1
        self.assertEqual(self.request('record_camera', frame=115)['type'], 'error')
        camera.delay = 0
        camera.playbackSpeed = 2
        self.assertEqual(self.request('record_camera', frame=115)['type'], 'error')
        self.assertEqual(camera.cameraKeyFrames, [])

    def test_record_requires_paused_view(self):
        self.mmdd.isPlaying = True
        self.assertEqual(self.request('record_camera', frame=115)['type'], 'error')
        self.assertEqual(self.mmdd.cameraControllers[0].cameraKeyFrames, [])
        self.assertTrue(self.mmdd.isPlaying)

    def test_play_pause_status(self):
        self.assertTrue(self.request('play')['data']['isPlaying'])
        self.assertFalse(self.request('pause')['data']['isPlaying'])
        self.assertEqual(self.request('status')['data']['vmdFrameRate'], 30)


if __name__ == '__main__':
    unittest.main()
