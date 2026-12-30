using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string MOVING = "Moving camera...", MOVE_FAILED = "Camera unavailable in this scene";
    private const string FREE_CAMERA = "Free Camera", EDIT_PHOTO = "Photo Tools";
    private const string TRACK = "Slide", LIFT = "Height", DOLLY = "Distance", TURN = "Yaw", TILT = "Pitch";
    private const string LENS = "FOV offset", HIDE = "Hide";
    private const string METRES = "0.00 m", ANGLES = "0' deg'";
    private const int CAMERA_TAB_Y = 511, CAMERA_TAB_H = 42, CAMERA_TAB_W = 248, CAMERA_TAB_X = PHOTO_RIGHT - CAMERA_TAB_W;
    private const int CAMERA_TIMEOUT = 3000;
    private static readonly (string Name, CameraMove Minus, CameraMove Plus)[] AXES =
    [
        (TRACK, CameraMove.Left, CameraMove.Right),
        (LIFT, CameraMove.Lower, CameraMove.Raise),
        (DOLLY, CameraMove.Backward, CameraMove.Forward),
        (TURN, CameraMove.TurnLeft, CameraMove.TurnRight),
        (TILT, CameraMove.Down, CameraMove.Up),
        (LENS, CameraMove.Narrow, CameraMove.Widen),
        (HIDE, CameraMove.HidePrevious, CameraMove.HideNext)
    ];

    private bool _freeCamera, _cameraPage;
    private readonly PhotoFlight _flight = new();
    private CameraDelta _motion;
    private CameraMove _moving;
    private ulong _deadline;
    private CameraPose _pose;
    private PhotoFrame? _livePhoto;
    private int _axis;

    private void _EndCamera()
    {
        _cameraPage = _freeCamera = false;
        _pose = default;
        _deadline = ORIGIN;
        _axis = ORIGIN;
        _moving = CameraMove.None;
        _livePhoto = null;
    }

    internal void UpdatePhoto(GameSession session)
    {
        if (_moving == CameraMove.None && TakingPhoto && _freeCamera && _cameraPage)
        {
            _motion = _flight.Read();
            if (_pose.Apply(CameraMove.Fly, _motion) != _pose) _moving = CameraMove.Fly;
        }

        if (_moving == CameraMove.None) return;

        if (_deadline == ORIGIN)
        {
            if (!session.MoveCamera(_moving, _motion)) _CameraFailed();
            else _deadline = SDL_GetTicks() + CAMERA_TIMEOUT;
            return;
        }

        var reply = session.TakePreview();
        if (reply == null && SDL_GetTicks() < _deadline) return;

        if (reply?.Photo == null || !reply.CanMove)
        {
            _CameraFailed();
            return;
        }

        _pose = _pose.Apply(_moving, _motion);
        _livePhoto = _moving == CameraMove.Reset ? null : reply.Photo;
        _studio?.Replace(_livePhoto ?? _photoFrame!);
        _moving = CameraMove.None;
        _deadline = ORIGIN;
        _renderedPhoto = null;
    }

    private void _CameraFailed()
    {
        _moving = CameraMove.None;
        _freeCamera = _cameraPage = false;
        _photoNotice = MOVE_FAILED;
        _noticeEnd = SDL_GetTicks() + PHOTO_STATUS;
    }

    private void _ResetPhoto(PhotoStudio studio)
    {
        if (_freeCamera && _livePhoto != null) _moving = CameraMove.Reset;
        studio.Replace(_photoFrame!);
        studio.Reset();
        _livePhoto = null;
        _renderedPhoto = null;
        _flight.Clear();
        _cameraPage = false;
        _axis = ORIGIN;
    }

    private void _CameraKey(SDL_Scancode key)
    {
        if (key is SDL_SCANCODE_LEFT or SDL_SCANCODE_RIGHT)
            _axis = _Wrap(_axis, key == SDL_SCANCODE_LEFT ? -STEP : STEP, AXES.Length);
        if (key is not (SDL_SCANCODE_UP or SDL_SCANCODE_DOWN)) return;

        _moving = key == SDL_SCANCODE_UP ? AXES[_axis].Plus : AXES[_axis].Minus;
    }

    private static float _CameraWidth => (PHOTO_RIGHT - PHOTO_LEFT) / (float)AXES.Length;
    private void _CameraClick(float x)
    {
        _axis = Math.Clamp((int)((x - PHOTO_LEFT) / _CameraWidth), ORIGIN, AXES.Length - STEP);
        _moving = (x - PHOTO_LEFT) % _CameraWidth < _CameraWidth / HALVES ? AXES[_axis].Minus : AXES[_axis].Plus;
    }

    private bool _CameraButtonHit(float x, float y) => _freeCamera && x is >= CAMERA_TAB_X and < PHOTO_RIGHT &&
        y is >= CAMERA_TAB_Y and < CAMERA_TAB_Y + CAMERA_TAB_H;

    private void _CameraPageButton(bool controller)
    {
        if (!_freeCamera) return;

        const int inset = 8, keyWidth = 82, labelWidth = CAMERA_TAB_W - keyWidth - inset * 3;
        var keys = _KeyLabel(controller, ControlId.Previous) + PAIR_SEPARATOR + _KeyLabel(controller, ControlId.Next);
        _Box(CAMERA_TAB_X, CAMERA_TAB_Y, CAMERA_TAB_W, CAMERA_TAB_H, INK, PHOTO_ALPHA);
        _Text(CAMERA_TAB_X + inset + keyWidth / HALVES, CAMERA_TAB_Y + inset, PHOTO_NORMAL, keys, PAPER,
            keyWidth, Face.ExtraBold);
        _PhotoHeading(PHOTO_RIGHT - inset - labelWidth / HALVES, CAMERA_TAB_Y + (CAMERA_TAB_H - PHOTO_NORMAL) / HALVES,
            PHOTO_NORMAL, _cameraPage ? EDIT_PHOTO : FREE_CAMERA, PAPER, labelWidth, Face.ExtraBold);
    }

    private void _CameraTools()
    {
        var position = _pose;
        string Length(float steps) => (steps * CameraPose.DISTANCE).ToString(METRES);
        string Angle(int degrees) => degrees.ToString(ANGLES);
        string[] values = [Length(position.X), Length(position.Z), Length(position.Y), Angle(position.Yaw), Angle(position.Pitch),
            Angle(position.Lens * CameraPose.DEGREES), position.Hidden.ToString()];
        Enumerable.Range(ORIGIN, AXES.Length).ToList().ForEach(index =>
            _PhotoTool(index, _CameraWidth, index == _axis, AXES[index].Name, values[index]));
    }
}
