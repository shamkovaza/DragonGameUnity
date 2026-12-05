using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Programmatic spark/dust particle systems for the Valley: campfire embers,
/// altar embers (hidden until the altar is lit — driven by Altar.LitChanged),
/// and slow golden dust over the pond. No mesh/prefab assets: the ParticleSystem
/// is configured in Awake; the builder only assigns <see cref="particleMat"/>.
/// </summary>
public class EmberParticles : MonoBehaviour
{
    public enum Kind { Fire, Altar, Dust }

    public Kind kind = Kind.Fire;
    [Tooltip("Additive URP particle material (Assets/Materials/EmberParticleAdditive.mat), made by the builder.")]
    public Material particleMat;

    ParticleSystem ps;
    Altar owner;

    void Awake()
    {
        Build();
        if (kind == Kind.Altar)
        {
            owner = GetComponentInParent<Altar>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    void OnEnable()
    {
        if (kind == Kind.Altar) Altar.LitChanged += OnLitChanged;
    }

    void OnDisable()
    {
        if (kind == Kind.Altar) Altar.LitChanged -= OnLitChanged;
    }

    void OnLitChanged(Altar a, bool lit)
    {
        if (a != owner || ps == null) return;
        if (lit) ps.Play(true);
        else ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    void Build()
    {
        ps = gameObject.AddComponent<ParticleSystem>();
        var main = ps.main;
        // t4-C: a freshly added ParticleSystem plays (playOnAwake default) — module writes
        // like main.duration would warn. Configure stopped, then start the non-altar kinds.
        main.playOnAwake = false;
        if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.stopAction = ParticleSystemStopAction.None;

        var emission = ps.emission;
        emission.enabled = true;
        var shape = ps.shape;
        shape.enabled = true;

        Gradient colorGrad;
        switch (kind)
        {
            case Kind.Altar:
                main.duration = 5f;
                main.maxParticles = 90;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 0.62f, 0.22f), new Color(1f, 0.4f, 0.1f));
                main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.1f);
                emission.rateOverTime = 12f;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.rotation = new Vector3(-90f, 0f, 0f); // cone axis along world up
                shape.angle = 18f;
                shape.radius = 0.35f;
                colorGrad = HotSparkGradient(1f);
                break;
            case Kind.Dust:
                main.duration = 8f;
                main.maxParticles = 60;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.22f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 0.86f, 0.55f), new Color(1f, 0.7f, 0.4f));
                main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.015f);
                emission.rateOverTime = 5f;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(13f, 0.9f, 13f);
                colorGrad = DustGradient();
                break;
            default: // Fire
                main.duration = 4f;
                main.maxParticles = 120;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1f, 0.72f, 0.28f), new Color(1f, 0.45f, 0.12f));
                main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.12f);
                emission.rateOverTime = 22f;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                shape.angle = 10f;
                shape.radius = 0.22f;
                colorGrad = HotSparkGradient(1f);
                break;
        }

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(colorGrad);

        var pr = GetComponent<ParticleSystemRenderer>();
        if (pr == null) pr = gameObject.AddComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.material = particleMat != null ? particleMat : FallbackMaterial();

        // Everything configured while stopped — now start the ambient systems.
        // (Altar stays silent until Altar.LitChanged.)
        if (kind != Kind.Altar)
        {
            main.playOnAwake = true;
            ps.Play(true);
        }
    }

    static Gradient HotSparkGradient(float startAlpha)
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.8f, 0.4f), 0f),
                new GradientColorKey(new Color(1f, 0.42f, 0.12f), 0.6f),
                new GradientColorKey(new Color(0.45f, 0.1f, 0.04f), 1f),
            },
            new[]
            {
                new GradientAlphaKey(startAlpha, 0f),
                new GradientAlphaKey(startAlpha * 0.85f, 0.45f),
                new GradientAlphaKey(0f, 1f),
            });
        return g;
    }

    static Gradient DustGradient()
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.88f, 0.6f), 0f),
                new GradientColorKey(new Color(1f, 0.75f, 0.45f), 1f),
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.45f, 0.25f),
                new GradientAlphaKey(0f, 1f),
            });
        return g;
    }

    static Material _fallback;
    static Material FallbackMaterial()
    {
        if (_fallback == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Legacy Shaders/Particles/Additive");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            _fallback = new Material(sh);
            _fallback.SetColor("_BaseColor", new Color(1f, 0.75f, 0.45f, 1f));
            if (_fallback.HasProperty("_Surface")) _fallback.SetFloat("_Surface", 1f);
            if (_fallback.HasProperty("_Blend")) _fallback.SetFloat("_Blend", 2f);
            if (_fallback.HasProperty("_Cull")) _fallback.SetFloat("_Cull", 0f);
            if (_fallback.HasProperty("_ZWrite")) _fallback.SetFloat("_ZWrite", 0f);
            _fallback.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _fallback.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            _fallback.renderQueue = 3000;
        }
        return _fallback;
    }
}
