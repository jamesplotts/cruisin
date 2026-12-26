using UnityEngine;

namespace Cruisin
{
    // Road sounds made in code (nothing recorded or borrowed): a looping engine note for cars, straight
    // trucks and diesel semis, tyre roar on the road, and the hiss of a semi's air brakes as it stops.
    internal static class SoundBank
    {
        private const int Rate = 22050;
        private const float Loop = 2f;      // seconds; every tone in a loop is a whole number of cycles

        private static AudioClip _car, _truck, _semi, _tires, _hiss;

        internal enum Class { Car, Truck, Semi }

        internal static AudioClip Engine(Class c)
        {
            switch (c)
            {
                case Class.Semi:
                    return _semi ?? (_semi = Make("Cruisin Diesel", EngineLoop(26f, 72f, 540f, 12f, 0.5f, 0.35f, 26)));
                case Class.Truck:
                    return _truck ?? (_truck = Make("Cruisin Truck", EngineLoop(32f, 98f, 260f, 15f, 0.35f, 0.08f, 32)));
                default:
                    return _car ?? (_car = Make("Cruisin Car", EngineLoop(40f, 140f, 380f, 18f, 0.25f, 0f, 40)));
            }
        }

        internal static AudioClip Tires => _tires ?? (_tires = Make("Cruisin Tires", TireLoop()));
        internal static AudioClip Hiss => _hiss ?? (_hiss = Make("Cruisin Air", HissShot()));

        private static AudioClip Make(string name, float[] data)
        {
            int pos = 0;
            return AudioClip.Create(name, data.Length, 1, Rate, false, buffer =>
            {
                for (int i = 0; i < buffer.Length; i++)
                    buffer[i] = pos < data.Length ? data[pos++] : 0f;
            }, newPos => pos = newPos);
        }

        // An engine at a steady speed: a thump at each firing (the block ringing at two resonances,
        // each firing a little stronger or weaker than the last, alternate ones more so), exhaust
        // rasp that swells with each firing, and for a diesel the clatter of injection.
        private static float[] EngineLoop(float fire, float body, float body2, float decay, float rasp, float clatter, int seed)
        {
            int n = (int)(Rate * Loop);
            int cycles = Mathf.RoundToInt(fire * Loop);
            var rng = new System.Random(seed);
            var gain = new float[cycles];
            for (int c = 0; c < cycles; c++)
                gain[c] = 0.75f + 0.5f * (float)rng.NextDouble() + (c % 2 == 0 ? 0.1f : -0.1f);
            var noise = Noise(n, rng, 0.18f);
            var fizz = Noise(n, rng, 0.9f);
            var raw = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float cyc = t * fire;
                int c = (int)cyc % cycles;
                float tau = (cyc - Mathf.Floor(cyc)) / fire;     // seconds since this firing
                float g = gain[c];
                float thump = g * Mathf.Exp(-tau * decay * fire / 10f) * Mathf.Sin(2f * Mathf.PI * body * tau);
                float ring = 0.35f * g * Mathf.Exp(-tau * decay * fire / 4f) * Mathf.Sin(2f * Mathf.PI * body2 * tau);
                float swell = 0.3f + 0.7f * Mathf.Exp(-tau * fire * 5f);
                float knock = clatter * g * Mathf.Exp(-tau * 900f) * fizz[i];
                raw[i] = thump + ring + rasp * swell * noise[i] + knock;
            }
            return Normalize(Smooth(raw, 0.45f), 0.9f);
        }

        // Tyres on the road: a long, steady low-end road rumble with a soft tread body, no pulsing
        // and no bright white-noise hiss.
        private static float[] TireLoop()
        {
            int n = (int)(Rate * 6f);
            var rng = new System.Random(77);
            var rumble = Smooth(Noise(n, rng, 0.06f), 0.06f);
            var dc = Smooth(rumble, 0.008f);
            for (int i = 0; i < n; i++)
                rumble[i] -= dc[i];
            Normalize(rumble, 1f);

            var tread = Smooth(Noise(n, rng, 0.16f), 0.16f);
            var treadLo = Smooth(tread, 0.05f);
            for (int i = 0; i < n; i++)
                tread[i] -= treadLo[i];
            Normalize(tread, 1f);

            var data = new float[n];
            for (int i = 0; i < n; i++)
                data[i] = rumble[i] * 0.85f + tread[i] * 0.18f;
            return Normalize(data, 0.7f);
        }

        // Air brakes setting as a semi stops: a sharp hiss that tails away.
        private static float[] HissShot()
        {
            int n = (int)(Rate * 0.9f);
            var rng = new System.Random(5);
            var white = new float[n];
            for (int i = 0; i < n; i++)
                white[i] = (float)(rng.NextDouble() * 2.0 - 1.0);
            var lo = Smooth(white, 0.3f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Mathf.Min(1f, t * 60f) * Mathf.Pow(1f - t, 2.2f);
                data[i] = (white[i] - lo[i]) * env;
            }
            return Normalize(data, 0.7f);
        }

        // Noise low-passed by a one-pole filter run round the loop twice, so it joins up seamlessly.
        private static float[] Noise(int n, System.Random rng, float k)
        {
            var white = new float[n];
            for (int i = 0; i < n; i++)
                white[i] = (float)(rng.NextDouble() * 2.0 - 1.0);
            return Smooth(white, k);
        }

        private static float[] Smooth(float[] x, float k)
        {
            var y = new float[x.Length];
            float s = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < x.Length; i++)
                {
                    s += (x[i] - s) * k;
                    y[i] = s;
                }
            return y;
        }

        private static float[] Normalize(float[] x, float peak)
        {
            float max = 1e-6f;
            foreach (float v in x)
                max = Mathf.Max(max, Mathf.Abs(v));
            for (int i = 0; i < x.Length; i++)
                x[i] *= peak / max;
            return x;
        }
    }

    // The sound of one vehicle near the camera: its engine (pitch rising through the gears and
    // dropping at each shift, louder pulling away), its tyres, and Doppler as it goes by.
    internal sealed class VehicleSound
    {
        private readonly GameObject _go;
        private readonly AudioSource _engine, _tires, _fx;
        private readonly SoundBank.Class _class;
        private readonly float[] _gears;
        private readonly float _loud;
        private Vector3 _lastPos;
        private bool _hasLast, _moving;
        private float _lastSpeed, _rpm, _throttle, _doppler = 1f;

        public VehicleSound(Vehicle v)
        {
            _class = v.Kind.Semi ? SoundBank.Class.Semi : Models.Trucks.Contains(v.Kind) ? SoundBank.Class.Truck : SoundBank.Class.Car;
            _gears = _class == SoundBank.Class.Semi ? new[] { 3f, 6f, 9.5f, 13.5f, 18f, 30f }
                : _class == SoundBank.Class.Truck ? new[] { 4f, 8.5f, 14f, 30f }
                : new[] { 6f, 13f, 30f };
            _loud = _class == SoundBank.Class.Semi ? 1f : _class == SoundBank.Class.Truck ? 0.8f : 0.6f;
            float reach = _class == SoundBank.Class.Semi ? 320f : _class == SoundBank.Class.Truck ? 260f : 200f;

            _go = new GameObject("Cruisin Sound") { layer = Models.Layer };
            _go.transform.SetParent(v.Body, false);
            _go.transform.localPosition = new Vector3(0f, 1f, v.Kind.Prefab != null ? v.Kind.Front - 1.2f : 1.5f);
            _engine = Source(SoundBank.Engine(_class), reach, true);
            _tires = Source(SoundBank.Tires, reach * 0.45f, true);
            _fx = Source(null, reach, false);
            _rpm = 0.75f;
        }

        private AudioSource Source(AudioClip clip, float reach, bool loop)
        {
            var a = _go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.clip = clip;
            a.spatialBlend = 1f;
            a.dopplerLevel = 0f;       // the floating origin would make Unity's jump; done by hand below
            a.spread = 60f;
            a.rolloffMode = AudioRolloffMode.Custom;
            a.maxDistance = reach;
            a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.03f, 1f), new Keyframe(0.1f, 0.35f),
                new Keyframe(0.25f, 0.12f), new Keyframe(0.5f, 0.04f), new Keyframe(1f, 0f)));
            a.volume = 0f;
            if (clip != null)
            {
                a.timeSamples = Random.Range(0, clip.samples);
                a.Play();
            }
            return a;
        }

        public bool Alive => _go != null;

        public void Destroy()
        {
            if (_go != null)
                Object.Destroy(_go);
        }

        public void Update(Vehicle v, float dt, Vector3 listener, float volume)
        {
            if (_go == null || dt <= 0f)
                return;
            float speed = v.Speed;
            float accel = (speed - _lastSpeed) / dt;

            // Throttle: open pulling away, part open cruising, shut when slowing.
            float wantThrottle = accel > 0.2f ? 1f : accel < -0.3f ? 0f : speed > 0.5f ? 0.45f : 0.2f;
            _throttle = Mathf.MoveTowards(_throttle, wantThrottle, dt * 2.5f);

            // Engine speed through the gears: up through each, and down again after a shift.
            float frac;
            int g = 0;
            while (g < _gears.Length - 1 && speed > _gears[g])
                g++;
            float lo = g == 0 ? 0f : _gears[g - 1];
            float r = Mathf.Clamp01((speed - lo) / Mathf.Max(0.1f, _gears[g] - lo));
            frac = g == 0 ? r : 0.4f + 0.6f * r;
            if (g == _gears.Length - 1)
                frac = Mathf.Min(frac, 0.4f + 0.6f * Mathf.Clamp01((speed - lo) / 12f));
            float wantRpm = speed < 0.2f ? 0.75f : 0.8f + 0.85f * frac;
            _rpm = Mathf.MoveTowards(_rpm, wantRpm, dt * (wantRpm < _rpm ? 3f : 1.2f));

            // Doppler from how fast it's closing on the camera.
            Vector3 pos = v.Front;
            if (_hasLast && Edge.Flat(pos, _lastPos) < 20f)
            {
                Vector3 vel = (pos - _lastPos) / dt;
                Vector3 to = listener - pos;
                float d = to.magnitude;
                float closing = d > 0.5f ? Vector3.Dot(vel, to / d) : 0f;
                float want = Mathf.Clamp(343f / (343f - closing * 0.8f), 0.85f, 1.18f);
                _doppler = Mathf.Lerp(_doppler, want, Mathf.Clamp01(dt * 8f));
            }
            _lastPos = pos;
            _hasLast = true;

            _engine.pitch = _rpm * _doppler;
            _engine.volume = volume * _loud * (0.4f + 0.6f * _throttle) * (0.75f + 0.35f * frac);
            float roll = Mathf.Clamp01(speed / 22f);
            _tires.pitch = (0.75f + speed / 45f) * _doppler;
            _tires.volume = volume * (0.14f + 0.2f * _loud) * Mathf.Pow(roll, 1.8f);

            if (speed > 2f)
                _moving = true;
            else if (speed < 0.05f && _moving)
            {
                _moving = false;
                if (_class == SoundBank.Class.Semi)
                    _fx.PlayOneShot(SoundBank.Hiss, volume * 0.6f);
            }
            _lastSpeed = speed;
        }
    }
}
