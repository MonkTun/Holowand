using System.Collections;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for audio.
///   holo.play_sound(name, {volume})
///   holo.play_music(name, {loop, volume, pitch, channel})  — channel defaults to "music"
///   holo.stop_music(channel?)
///   holo.set_music(channel, {volume, pitch})  — adjust a playing music channel
///   holo.fade_out_music(duration, channel?)
///   holo.fade_out_all(duration)
/// Multiple music channels (e.g. "music", "ambience") can play simultaneously.
/// </summary>
public class AudioBridge : MonoBehaviour
{
    private static AudioBridge _instance;
    public static AudioBridge Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<AudioBridge>();
            return _instance;
        }
    }

    private readonly Dictionary<string, AudioSource> _musicChannels = new Dictionary<string, AudioSource>();
    private readonly List<AudioSource> _activeSfx = new List<AudioSource>();
    private readonly Queue<AudioSource> _sfxPool = new Queue<AudioSource>();
    private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>();

    private void Awake()
    {
        _instance = this;
    }

    public void Register(Script script, Table holo)
    {
        holo["play_sound"] = DynValue.NewCallback((ctx, args) =>
        {
            string name = args.AsStringUsingMeta(ctx, 0, "play_sound");
            Table opts = args.Count > 1 && args[1].Type == DataType.Table ? args[1].Table : null;
            PlaySound(name, opts);
            return DynValue.Nil;
        });
        holo["play_music"] = DynValue.NewCallback((ctx, args) =>
        {
            string name = args.AsStringUsingMeta(ctx, 0, "play_music");
            Table opts = args.Count > 1 && args[1].Type == DataType.Table ? args[1].Table : null;
            PlayMusic(name, opts);
            return DynValue.Nil;
        });
        holo["stop_music"] = DynValue.NewCallback((ctx, args) =>
        {
            string channel = args.Count > 0 && args[0].Type == DataType.String ? args[0].String : "music";
            StopMusic(channel);
            return DynValue.Nil;
        });
        holo["set_music"] = DynValue.NewCallback((ctx, args) =>
        {
            string channel = args.AsStringUsingMeta(ctx, 0, "set_music");
            Table opts = args.Count > 1 && args[1].Type == DataType.Table ? args[1].Table : null;
            SetMusic(channel, opts);
            return DynValue.Nil;
        });
        holo["fade_out_music"] = DynValue.NewCallback((ctx, args) =>
        {
            float duration = args.Count > 0 && args[0].Type == DataType.Number ? (float)args[0].Number : 1f;
            string channel = args.Count > 1 && args[1].Type == DataType.String ? args[1].String : "music";
            FadeOutMusic(duration, channel);
            return DynValue.Nil;
        });
        holo["fade_out_all"] = DynValue.NewCallback((ctx, args) =>
        {
            float duration = args.Count > 0 && args[0].Type == DataType.Number ? (float)args[0].Number : 1f;
            FadeOutAll(duration);
            return DynValue.Nil;
        });
    }

    // --- Music channels ---

    private AudioSource GetMusicChannel(string channel)
    {
        if (_musicChannels.TryGetValue(channel, out AudioSource src))
            return src;

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = true;
        _musicChannels[channel] = src;
        return src;
    }

    private void PlayMusic(string clipName, Table opts)
    {
        AudioClip clip = LoadClip(clipName);
        if (clip == null) return;

        string channel = "music";
        bool loop = true;
        float volume = 0.5f;
        float pitch = 1f;

        if (opts != null)
        {
            var ch = opts.Get("channel");
            if (ch.Type == DataType.String) channel = ch.String;
            var loopVal = opts.Get("loop");
            if (loopVal.Type == DataType.Boolean) loop = loopVal.Boolean;
            var volVal = opts.Get("volume");
            if (volVal.Type == DataType.Number) volume = Mathf.Clamp01((float)volVal.Number);
            var pitchVal = opts.Get("pitch");
            if (pitchVal.Type == DataType.Number) pitch = Mathf.Clamp((float)pitchVal.Number, 0.1f, 3f);
        }

        var src = GetMusicChannel(channel);
        src.clip = clip;
        src.loop = loop;
        src.volume = volume;
        src.pitch = pitch;
        src.Play();
    }

    private void SetMusic(string channel, Table opts)
    {
        if (!_musicChannels.TryGetValue(channel, out AudioSource src)) return;
        if (opts == null) return;

        var volVal = opts.Get("volume");
        if (volVal.Type == DataType.Number)
            src.volume = Mathf.Clamp01((float)volVal.Number);

        var pitchVal = opts.Get("pitch");
        if (pitchVal.Type == DataType.Number)
            src.pitch = Mathf.Clamp((float)pitchVal.Number, 0.1f, 3f);
    }

    private void StopMusic(string channel)
    {
        if (_musicChannels.TryGetValue(channel, out AudioSource src))
            src.Stop();
    }

    private void FadeOutMusic(float duration, string channel)
    {
        if (_musicChannels.TryGetValue(channel, out AudioSource src) && src.isPlaying)
            StartCoroutine(FadeOutCoroutine(src, duration));
    }

    private void FadeOutAll(float duration)
    {
        foreach (var kvp in _musicChannels)
        {
            if (kvp.Value.isPlaying)
                StartCoroutine(FadeOutCoroutine(kvp.Value, duration));
        }
        foreach (var src in _activeSfx)
        {
            if (src != null && src.isPlaying)
                StartCoroutine(FadeOutCoroutine(src, duration));
        }
    }

    // --- SFX ---

    private AudioSource GetSfxSource()
    {
        if (_sfxPool.Count > 0)
            return _sfxPool.Dequeue();

        var src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        return src;
    }

    private void PlaySound(string clipName, Table opts)
    {
        AudioClip clip = LoadClip(clipName);
        if (clip == null) return;

        float volume = 1f;
        if (opts != null)
        {
            var volVal = opts.Get("volume");
            if (volVal.Type == DataType.Number)
                volume = Mathf.Clamp01((float)volVal.Number);
        }

        var src = GetSfxSource();
        src.clip = clip;
        src.volume = volume;
        src.pitch = 1f;
        src.Play();
        _activeSfx.Add(src);
    }

    // --- Fade / cleanup ---

    private IEnumerator FadeOutCoroutine(AudioSource source, float duration)
    {
        float startVolume = source.volume;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (source == null) yield break;
            source.volume = Mathf.Lerp(startVolume, 0f, elapsed / duration);
            yield return null;
        }
        if (source != null)
        {
            source.Stop();
            source.volume = startVolume;
        }
    }

    private void Update()
    {
        for (int i = _activeSfx.Count - 1; i >= 0; i--)
        {
            if (_activeSfx[i] == null || !_activeSfx[i].isPlaying)
            {
                if (_activeSfx[i] != null)
                {
                    _activeSfx[i].pitch = 1f;
                    _sfxPool.Enqueue(_activeSfx[i]);
                }
                _activeSfx.RemoveAt(i);
            }
        }
    }

    private AudioClip LoadClip(string clipName)
    {
        string key = clipName.ToLowerInvariant();
        if (_clipCache.TryGetValue(key, out AudioClip cached))
            return cached;

        AudioClip clip = Resources.Load<AudioClip>("Audio/" + clipName);
        if (clip == null)
        {
            Debug.LogWarning($"[Lua] Audio clip not found: Resources/Audio/{clipName}");
            return null;
        }

        _clipCache[key] = clip;
        return clip;
    }

    public void StopAll()
    {
        foreach (var kvp in _musicChannels)
        {
            if (kvp.Value != null) kvp.Value.Stop();
        }
        foreach (var src in _activeSfx)
        {
            if (src != null) src.Stop();
        }
        _activeSfx.Clear();
    }
}
