# Adapter for VNGE 42.9 / MMD Director 2.9.4. Executed on Studio's main thread.
import json
import os


def failure(code, message):
    return {'type': 'error', 'code': code, 'message': message}


def has_live_snapshots(game):
    snapshots = getattr(game.gdata, 'mcp_animation_snapshots', {})
    if not snapshots:
        return False
    from Studio import Studio
    objects = Studio.Instance.dicObjectCtrl
    return any(objects.ContainsKey(key) and objects[key] == saved['obj'] for key, saved in snapshots.items())


def project(game, mmdd, command):
    config = getattr(game.gdata, 'mmdd_config', None)
    if command == 'bake_pose':
        return failure('BAKE_POSE_UNSUPPORTED', 'MMDD dummy bones and IK cannot be mapped reliably to persistent Studio FK. Pose unchanged.')
    if command != 'project_status':
        if mmdd.isPlaying or has_live_snapshots(game):
            return failure('CONTROL_CONFLICT', 'Pause MMDD and resolve native animation snapshots first')
        if command == 'project_save':
            mmdd.saveToScene('save')
        else:
            from mmddirector import loadFromPNG
            # The automatic load hook clears all tracks. Check the slot before doing so.
            setting = loadFromPNG('mmddirectorData', 'save')
            if not setting or 'general' not in setting:
                return failure('MMDD_PROJECT_MISSING', 'No MMDD project in the current scene save slot')
            try:
                mmdd.cleanup()
                error = mmdd.loadFromScene('save')
            except Exception as exc:
                error = str(exc) or 'MMDD import failed'
            if error:
                result = failure('MMDD_PROJECT_LOAD_FAILED', str(error))
                result['partialMutation'] = True
                return result
    return {'type': 'success', 'command': command, 'data': {
        'initialized': True, 'slot': 'save', 'dataSet': 'mmddirectorData',
        'autoSave': getattr(config, 'autoSave', None), 'autoLoad': getattr(config, 'autoLoad', None),
        'sceneDataSupported': getattr(game, 'isSceneDataSaveSupported', None),
        'isPlaying': bool(mmdd.isPlaying), 'frame': float(mmdd.curFrame),
        'cameraCount': len(mmdd.cameraControllers),
        'motions': [{'actor': str(aid), 'enabled': bool(c.Enable),
                     'characterId': getattr(getattr(getattr(c, 'ociChar', None), 'objectInfo', None), 'dicKey', None)}
                    for aid, c in mmdd.motionControllers.items()]}}


def motion_state(mmdd):
    return {'motions': [{'actor': str(aid), 'characterId': getattr(getattr(getattr(c, 'ociChar', None), 'objectInfo', None), 'dicKey', None),
                         'enabled': bool(c.Enable), 'speed': float(c.playbackSpeed),
                         'delay': int(round(c.delay * 30)), 'file': getattr(c, 'FileName', None),
                         'hasMorph': aid in mmdd.morphControllers}
                        for aid, c in mmdd.motionControllers.items()],
            'morphActors': [str(aid) for aid in mmdd.morphControllers],
            'startFrame': float(mmdd.StartFrame), 'endFrame': float(mmdd.EndFrame),
            'totalFrame': float(mmdd.totalFrame)}


def clear_enable_job(game, controller):
    # createMotionController queues a retry that would otherwise undo an explicit disable.
    jobs = getattr(game, 'updFuncJob', [])
    for job in list(jobs):
        if job[1] is controller and getattr(job[0], '__name__', '') == 'enableAndCheck':
            jobs.remove(job)


def motion_command(game, mmdd, command, req):
    def integer(n):
        return not isinstance(n, bool) and isinstance(n, (int, long)) and n >= 0

    def success():
        return {'type': 'success', 'command': command, 'data': motion_state(mmdd)}

    if command == 'motion_list':
        return success()
    if mmdd.isPlaying or has_live_snapshots(game):
        return failure('CONTROL_CONFLICT', 'Pause MMDD and resolve native animation snapshots first')
    if command == 'set_range':
        start, end = req.get('startFrame'), req.get('endFrame')
        mmdd.refreshTotalFrame()
        if not integer(start) or not integer(end) or not start < end <= mmdd.totalFrame:
            return failure('INVALID_ARGUMENT', 'Require 0 <= startFrame < endFrame <= totalFrame')
        mmdd.setStartFrame(0)
        mmdd.setEndFrame(end)
        mmdd.setStartFrame(start)
        return success()

    path = req.get('path')
    if command.startswith('load_'):
        ext = '.wav' if command == 'load_audio' else '.vmd'
        if not path or not os.path.isabs(path) or os.path.splitext(path)[1].lower() != ext:
            return failure('INVALID_ARGUMENT', 'Expected an absolute local ' + ext + ' path')
        if not os.path.isfile(path):
            return failure('FILE_NOT_FOUND', 'File does not exist on the game host')
    enabled, speed, delay = req.get('enabled'), req.get('speed'), req.get('delay')
    if any(req.get(k) is not None and not isinstance(req[k], bool) for k in ('enabled', 'replace')):
        return failure('INVALID_ARGUMENT', 'Expected boolean enabled and replace')
    if command != 'load_audio':
        cid = req.get('characterId')
        if not integer(cid):
            return failure('INVALID_ARGUMENT', 'Expected a characterId')
        actors = list(game.scene_get_all_females()) + list(game.scene_get_all_males())
        actor = next((a for a in (entry.as_actor for entry in actors) if a.objctrl.objectInfo.dicKey == cid), None)
        if actor is None:
            return failure('CHARACTER_NOT_FOUND', 'No such VNGE character')
        mc = mmdd.getMotionController(actor)
        if command == 'load_motion' and mc is not None and not req.get('replace'):
            return failure('MOTION_EXISTS', 'Use replace=true to replace motion and remove linked morphs')
        if command in ('motion_set', 'remove_motion') and mc is None:
            return failure('MOTION_NOT_FOUND', 'Character has no motion controller')
        if command == 'motion_set':
            if enabled is None and speed is None and delay is None:
                return failure('INVALID_ARGUMENT', 'Supply enabled, speed or delay')
            if speed is not None and (isinstance(speed, bool) or not isinstance(speed, (int, long, float)) or not 0 < speed < float('inf')):
                return failure('INVALID_ARGUMENT', 'Expected positive finite speed')
            if delay is not None and not integer(delay):
                return failure('INVALID_ARGUMENT', 'Delay is a nonnegative number of VMD frames')
        if command in ('load_motion', 'load_morph'):
            from vmdlib import VmdLib
            frames = VmdLib.loadVmd(path)
            if len(frames) != 5 or not frames[1 if command == 'load_motion' else 2]:
                return failure('INVALID_VMD', 'No matching VMD keyframes. Existing controller unchanged.')

    try:
        if command == 'load_audio':
            error = mmdd.loadWavFile(path, False)
            if error:
                return failure('AUDIO_LOAD_FAILED', str(error))
        elif command == 'load_motion':
            if mc is not None:
                clear_enable_job(game, mc)
            # This factory already binds and registers the controller in MMDD 2.9.4.
            mc = mmdd.createMotionController(actor)
            mc.importBoneKeyframes(path, frames[1], 'renew')
            mc.importIkKeyframes(frames[4])
            mmdd.postProcessForMotionImport(actor)
            if enabled is False:
                clear_enable_job(game, mc)
                mc.setEnable(False)
        elif command == 'load_morph':
            mp = mmdd.createMorphController(actor)
            mp.importMorphKeyframes(path, frames[2], 'renew')
            if mmdd.getMorphController(actor) is not mp:
                raise ValueError('Morph registration failed')
        elif command == 'remove_motion':
            clear_enable_job(game, mc)
            mmdd.deleteMotionController(mc)
        elif command == 'motion_set':
            if speed is not None:
                mc.playbackSpeed = float(speed)
            if delay is not None:
                mc.delay = delay / 30.0
            if enabled is not None:
                if not enabled:
                    clear_enable_job(game, mc)
                mc.setEnable(enabled)
        mmdd.refreshTotalFrame()
        mmdd.gotoFrame(min(mmdd.curFrame, mmdd.totalFrame))
        mmdd.update(True)
        return success()
    except Exception as exc:
        result = failure('MMDD_FAILED', str(exc))
        result['partialMutation'] = True
        return result


def dispatch(request):
    try:
        import vngameengine
        game = getattr(vngameengine, 'vnge_game', None)
    except ImportError:
        game = None
    if getattr(getattr(game, 'gdata', None), 'mmdd', None) is None:
        return failure('MMDD_NOT_INITIALIZED', 'MMDD is not initialized. Open VNGE > Utilities > MMD Director first.')
    if vngameengine.vnge_version != '42.9':
        raise ValueError('Unsupported VNGE version; this adapter targets 42.9 / MMDD 2.9.4.')
    mmdd = game.gdata.mmdd
    command = request.get('command')
    if command == 'prepare_sample':
        from System import Action, Double
        mmdd.refreshTotalFrame()
        if request['lastSecond'] * 30 > mmdd.totalFrame + 0.0001:
            return failure('INVALID_ARGUMENT', 'Requested sample exceeds MMDD totalFrame')
        mmdd.stop()
        if mmdd.isPlaying:
            return failure('CONTROL_CONFLICT', 'MMDD did not pause')

        def sample(seconds):
            if game.gdata.mmdd is not mmdd or mmdd.isPlaying:
                raise ValueError('MMD Director was replaced or resumed during sampling')
            mmdd.gotoFrame(round(seconds * 30, 6))
            mmdd.update(True)

        global mmdd_sampler
        mmdd_sampler = Action[Double](sample)
        return {'type': 'success'}
    if command in ('load_motion', 'load_morph', 'motion_list', 'motion_set', 'remove_motion', 'set_range', 'load_audio'):
        return motion_command(game, mmdd, command, request)
    if command in ('project_status', 'project_save', 'project_load', 'bake_pose'):
        return project(game, mmdd, command)
    if command not in ('status', 'pause', 'seek', 'play', 'load_camera', 'record_camera', 'export_camera'):
        raise ValueError('Unsupported MMDD command')

    frame = request.get('frame')
    if command in ('seek', 'record_camera'):
        if isinstance(frame, bool) or not isinstance(frame, (int, long)) or frame < 0:
            raise ValueError('frame must be a non-negative integer')
    index = request.get('cameraIndex')
    if index is not None and (isinstance(index, bool) or not isinstance(index, (int, long)) or index < 0):
        raise ValueError('cameraIndex must be a non-negative integer')
    path = request.get('path')
    if command in ('load_camera', 'export_camera'):
        if not path or not os.path.isabs(path) or os.path.splitext(path)[1].lower() != '.vmd':
            raise ValueError('path must be an absolute game-host .vmd path')
        if command == 'load_camera' and not os.path.isfile(path):
            raise ValueError('Camera VMD does not exist')
        if command == 'export_camera' and (os.path.exists(path) or not os.path.isdir(os.path.dirname(path))):
            raise ValueError('Export requires an existing parent directory and a new filename')

    if command == 'seek':
        mmdd.refreshTotalFrame()
        if frame > mmdd.totalFrame:
            raise ValueError('frame exceeds totalFrame; no clamped seek was performed')
    if command == 'record_camera' and mmdd.isPlaying:
        raise ValueError('Pause MMDD before adjusting and recording the camera')
    if command in ('pause', 'seek', 'load_camera'):
        mmdd.stop()
        if mmdd.isPlaying:
            raise ValueError('MMDD did not pause')

    if command == 'seek':
        mmdd.gotoFrame(frame)
        mmdd.update(True)
    elif command == 'play':
        mmdd.start()
        if not mmdd.isPlaying:
            raise ValueError('MMDD refused playback; check assets and controller verification')
    elif command == 'load_camera':
        from vmdlib import VmdLib
        result = VmdLib.loadVmd(path)
        if len(result) != 5 or not result[3]:
            raise ValueError('Invalid VMD or no camera keyframes')
        controller = mmdd.loadCameraKeyframes(path, result[3])
        if controller is None:
            raise ValueError('MMDD could not construct camera controller')
        mmdd.enableCameraController(controller, True)
        mmdd.refreshTotalFrame()
        mmdd.update(True)
    elif command in ('record_camera', 'export_camera'):
        if index is not None:
            if index >= len(mmdd.cameraControllers):
                raise ValueError('cameraIndex is out of range')
            controller = mmdd.cameraControllers[index]
        else:
            controller = mmdd.getEnabledMainCamera()
        if controller is not None and not hasattr(controller, 'KeyframesForExport'):
            raise ValueError('Selected camera is a follow camera; load or select a VMD camera track first')
        if command == 'record_camera':
            if controller is not None and (controller.delay != 0 or controller.playbackSpeed != 1):
                raise ValueError('Recording requires camera delay=0 and playbackSpeed=1, as in MMDD keyframe editing')
            # Capture before evaluation changes the hand-adjusted view.
            if controller is None:
                from vmdlib import CameraController
                controller = CameraController('MCP Camera', [])
                mmdd.addCameraController(controller)
            if controller.bindCameraId is not None:
                raise ValueError('Recording supports the main Studio camera only')
            keyframe = controller.createKeyframeFromCurrentCamera(frame, None)
            controller.updateKeyframe(keyframe)
            mmdd.refreshTotalFrame()
            mmdd.gotoFrame(frame)
            mmdd.update(True)
        else:
            if controller is None or not controller.KeyframesForExport:
                raise ValueError('No camera keyframes to export')
            from vmdlib import VmdLib
            # Reserve the filename atomically; never overwrite an existing file.
            descriptor = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            os.close(descriptor)
            ok, message = VmdLib.saveVmd(path, None, None, controller.KeyframesForExport, None)
            if not ok:
                os.remove(path)
                raise ValueError('VMD export failed: ' + str(message))

    data = {
        'vngeVersion': vngameengine.vnge_version, 'adapterTarget': 'MMDD 2.9.4',
        'isPlaying': bool(mmdd.isPlaying), 'frame': float(mmdd.curFrame),
        'playFPS': float(mmdd.playFPS), 'vmdFrameRate': 30,
        'totalFrame': float(mmdd.totalFrame), 'startFrame': float(mmdd.StartFrame),
        'endFrame': float(mmdd.EndFrame), 'timerMode': mmdd.playTimer,
        'cameras': [{'index': i, 'name': getattr(c, 'FileName', c.__class__.__name__), 'enabled': bool(c.enable),
                     'keyframes': len(c.KeyframesForExport) if hasattr(c, 'KeyframesForExport') else None,
                     'maxFrame': float(c.maxFrameNo) if hasattr(c, 'maxFrameNo') else None,
                     'delay': getattr(c, 'delay', None), 'playbackSpeed': getattr(c, 'playbackSpeed', None)}
                    for i, c in enumerate(mmdd.cameraControllers)]
    }
    return {'type': 'success', 'command': command, 'data': data}


try:
    mmdd_response_json = json.dumps(dispatch(json.loads(mmdd_request_json)))
except Exception as error:
    mmdd_response_json = json.dumps(failure('MMDD_FAILED', str(error)))
