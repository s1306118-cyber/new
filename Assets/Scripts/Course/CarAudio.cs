using UnityEngine;

namespace DrivingClass
{
    /// <summary>以程式合成的引擎、加速與煞車聲(不需要音效檔)。音量跟隨設定頁的總音量。</summary>
    public class CarAudio : MonoBehaviour
    {
        const int Rate = 44100;
        DrivableCar _car;
        AudioSource _engine, _intake, _brake, _oneShot;
        AudioClip _pedalHiss, _throttleBlip, _brakeThump;
        bool _wasBraking, _wasGas;
        float _load;

        /// <param name="engine">VPP 車輛自帶引擎聲時傳 false,只加煞車聲與油門聲。</param>
        public void Init(DrivableCar car, bool engine)
        {
            _car = car;
            if (engine)
            {
                _engine = Loop(EngineClip());
                _intake = Loop(NoiseClip("Intake", 1f, 0.08f, 0f));
            }
            _brake = Loop(NoiseClip("Brake", 1f, 0.35f, 2300f, 0.35f));
            _oneShot = gameObject.AddComponent<AudioSource>();
            _pedalHiss = HissClip();
            _throttleBlip = ThrottleBlipClip();
            _brakeThump = BrakeThumpClip();
            if (!engine) _intake = Loop(NoiseClip("Intake", 1f, 0.08f, 0f));   // VPP 車也要有油門聲
        }

        AudioSource Loop(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.volume = 0f;
            s.spatialBlend = 0f;
            s.Play();
            return s;
        }

        void Update()
        {
            if (_car == null) return;
            float dt = Time.deltaTime;
            float v = _car.ForwardSpeed, speed = Mathf.Abs(v);
            float axis = _car.InputEnabled ? DriveInput.Vertical : 0f;
            bool hand = _car.InputEnabled && DriveInput.BrakeAmount > 0.05f;
            bool braking = hand || (speed > 0.15f && axis * v < 0f);
            bool gas = !braking && Mathf.Abs(axis) > 0.01f;
            _load = Mathf.MoveTowards(_load, gas ? 1f : 0f, (gas ? 2.5f : 4f) * dt);

            if (_engine != null)
            {
                // 兩段模擬換檔:每段內轉速由低升高
                float rev = speed < 4f ? speed / 4f : 0.35f + Mathf.Clamp01((speed - 4f) / 4f) * 0.65f;
                float pitch = 0.8f + rev * 0.9f + _load * 0.5f;
                _engine.pitch = Mathf.Lerp(_engine.pitch, pitch, 1f - Mathf.Exp(-10f * dt));
                _engine.volume = 0.18f + _load * 0.5f + rev * 0.12f;      // 踩油門時明顯變大聲
            }
            if (_intake != null)
            {
                float rev2 = Mathf.Clamp01(speed / 8f);
                _intake.pitch = 0.7f + rev2 + _load * 0.3f;
                _intake.volume = _load * 0.55f;                          // 進氣呼嘯聲
            }
            // 剛踩下油門:一聲短促的加速轟鳴
            if (gas && !_wasGas) _oneShot.PlayOneShot(_throttleBlip, 0.8f);
            _wasGas = gas;

            // 煞車:速度越快尖嘯聲越大;剛踩下煞車有一聲踏板聲
            float target = braking && speed > 0.15f ? Mathf.Lerp(0.25f, 0.75f, speed / 8f) : 0f;
            _brake.volume = Mathf.MoveTowards(_brake.volume, target, 4f * dt);
            _brake.pitch = 0.85f + Mathf.Clamp01(speed / 8f) * 0.3f;
            if (braking && !_wasBraking)
            {
                _oneShot.PlayOneShot(_pedalHiss, 0.8f);
                _oneShot.PlayOneShot(_brakeThump, 0.7f);
            }
            _wasBraking = braking;
        }

        static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip EngineClip()
        {
            var d = new float[Rate];                    // 1 秒,整數頻率可無縫循環
            var rng = new System.Random(1);
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate * 2f * Mathf.PI;
                low += ((float)rng.NextDouble() * 2f - 1f - low) * 0.05f;
                float s = Mathf.Sin(t * 55f) * 0.5f + Mathf.Sin(t * 110f) * 0.28f
                        + Mathf.Sin(t * 165f) * 0.14f + Mathf.Sin(t * 27f) * 0.18f;
                d[i] = (s * (0.85f + 0.15f * Mathf.Sin(t * 13f)) + low * 0.6f) * 0.6f;
            }
            return Make("Engine", d);
        }

        static AudioClip NoiseClip(string name, float seconds, float smooth, float tone, float toneGain = 0.18f)
        {
            var d = new float[(int)(Rate * seconds)];
            var rng = new System.Random(2);
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                low += ((float)rng.NextDouble() * 2f - 1f - low) * smooth;
                float sq = tone > 0f ? Mathf.Sin(i / (float)Rate * 2f * Mathf.PI * tone) * toneGain : 0f;
                d[i] = low * 0.8f + sq;
            }
            return Make(name, d);
        }

        // 加速轟鳴:頻率由低往上掃,帶一點噪音,約 0.6 秒
        static AudioClip ThrottleBlipClip()
        {
            var d = new float[(int)(Rate * 0.6f)];
            var rng = new System.Random(4);
            float phase = 0f, low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float u = i / (float)d.Length;
                float freq = 70f + 150f * Mathf.Sin(u * Mathf.PI * 0.5f);
                phase += freq / Rate * 2f * Mathf.PI;
                low += ((float)rng.NextDouble() * 2f - 1f - low) * 0.12f;
                float env = Mathf.Min(1f, u * 12f) * (1f - u) * (1f - u);
                float saw = (phase / Mathf.PI) % 2f - 1f;
                d[i] = (saw * 0.45f + Mathf.Sin(phase * 2f) * 0.2f + low * 0.5f) * env * 0.8f;
            }
            return Make("ThrottleBlip", d);
        }

        // 煞車踏板聲:短促低沉的一下「咚」
        static AudioClip BrakeThumpClip()
        {
            var d = new float[(int)(Rate * 0.18f)];
            for (int i = 0; i < d.Length; i++)
            {
                float u = i / (float)d.Length;
                float freq = 110f - 50f * u;
                d[i] = Mathf.Sin(i / (float)Rate * 2f * Mathf.PI * freq) * (1f - u) * (1f - u) * 0.7f;
            }
            return Make("BrakeThump", d);
        }

        static AudioClip HissClip()
        {
            var d = new float[Rate / 4];
            var rng = new System.Random(3);
            for (int i = 0; i < d.Length; i++)
            {
                float k = 1f - i / (float)d.Length;
                d[i] = ((float)rng.NextDouble() * 2f - 1f) * k * k * 0.35f;
            }
            return Make("PedalHiss", d);
        }
    }
}
