namespace TerrariaMod.Player
{
    // PlayerEyeHelper.UpdateEyeFrameToShow / SetStateByPlayerInfo, original 1.4.5.6.
    public sealed class PlayerEyeState
    {
        private int _state;
        private int _ticks;
        public int Frame { get; private set; }

        public void Reset() { _state = 0; _ticks = 0; Frame = 0; }
        public void BlinkOnHurt() { _state = 3; _ticks = 0; Frame = 2; }

        public void Tick(bool sleeping, bool lowLife, bool blind, bool tipsy, bool poisoned, bool harshWeather = false)
        {
            int state = blind ? 5 : _state == 3 && _ticks < 20 ? 3 : sleeping ? 2 :
                lowLife ? 4 : tipsy ? 6 : poisoned ? 7 : harshWeather ? 1 : 0;
            if (state != _state) { _state = state; _ticks = 0; }
            switch (_state)
            {
                case 0:
                    int blink = _ticks % 240 - 234;
                    Frame = blink < 0 ? 0 : blink < 2 || blink >= 4 ? 1 : 2;
                    break;
                case 1: Frame = _ticks % 120 >= 114 ? 2 : 1; break;
                case 2: Frame = _ticks >= 120 ? 2 : _ticks >= 60 ? 1 : lowLife ? 1 : 0; break;
                case 3: case 5: Frame = 2; break;
                default: Frame = _ticks % 120 >= 100 ? 2 : 1; break;
            }
            _ticks++;
        }
    }
}
