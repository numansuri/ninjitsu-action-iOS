using UnityEngine;

internal enum CombatSound { Unarmed, Sword, Nunchaku, Counter, Warning }

internal static class CombatAudio
{
    static readonly AudioClip[] clips = new AudioClip[5];

    public static void Impact(FightingStyle style, Vector3 point)
    {
        Play(style switch
        {
            FightingStyle.Sword => CombatSound.Sword,
            FightingStyle.Nunchaku => CombatSound.Nunchaku,
            _ => CombatSound.Unarmed
        }, point);
    }

    public static void Play(CombatSound sound, Vector3 point)
    {
        int index = (int)sound;
        if (!clips[index]) clips[index] = CreateClip(sound);
        AudioSource.PlayClipAtPoint(clips[index], point, sound == CombatSound.Warning ? 0.21f : 0.47f);
    }

    static AudioClip CreateClip(CombatSound sound)
    {
        const int rate = 22050;
        float frequency = sound switch
        {
            CombatSound.Sword => 880f,
            CombatSound.Nunchaku => 330f,
            CombatSound.Counter => 580f,
            CombatSound.Warning => 470f,
            _ => 95f
        };
        bool cue = sound == CombatSound.Counter || sound == CombatSound.Warning;
        float decay = cue ? 20f : 35f;
        var samples = new float[Mathf.RoundToInt(rate * (cue ? 0.24f : 0.13f))];
        var noise = new System.Random(17);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float angle = 2f * Mathf.PI * frequency * t;
            float tone = Mathf.Sin(angle) + 0.28f * Mathf.Sin(angle * 1.75f);
            float impact = cue ? 0f : ((float)noise.NextDouble() * 2f - 1f) * Mathf.Exp(-55f * t);
            float envelope = Mathf.Min(1f, t * 550f) * Mathf.Exp(-decay * t) * Mathf.Clamp01((samples.Length - i) / 150f);
            samples[i] = (0.46f * tone + 0.33f * impact) * envelope;
        }
        var clip = AudioClip.Create(sound.ToString(), samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
