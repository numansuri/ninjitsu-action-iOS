using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(10)]
public class GameManager : MonoBehaviour
{
    public static GameManager I;
    public Player player;
    public Hud hud;
    public GameObject bladePrefab, throwerPrefab, elitePrefab, pickupPrefab;
    public Vector3 playerSpawn;
    public Material fxMaterial;
    public List<Ninja> ninjas = new List<Ninja>();
    public int wave, kills, best;
    public bool playing;
    readonly HashSet<Ninja> attackers = new HashSet<Ninja>();
    float hapticCooldown;
    int pendingSpawns;

    void Awake()
    {
        I = this;
        Fx.baseMaterial = fxMaterial;
        Application.targetFrameRate = 60;
        best = PlayerPrefs.GetInt("best", 0);
    }

    void Start() { hud.ShowTitle(best); if (DemoBot.Enabled) StartGame(); }

    public void StartGame()
    {
        foreach (var n in ninjas) if (n) Destroy(n.gameObject);
        ninjas.Clear(); attackers.Clear();
        wave = 0; kills = 0;
        StopAllCoroutines();
        foreach (var p in FindObjectsByType<Pickup>(FindObjectsSortMode.None)) Destroy(p.gameObject);
        foreach (var sh in FindObjectsByType<Shuriken>(FindObjectsSortMode.None)) Destroy(sh.gameObject);
        player.Respawn(playerSpawn);
        playing = true;
        hud.ShowGame();
        StartCoroutine(NextWave(1.5f));
    }

    IEnumerator NextWave(float delay)
    {
        yield return new WaitForSeconds(delay);
        wave++;
        hud.Banner($"WAVE {wave}");
        int count = 2 + wave * 2;
        pendingSpawns = count;
        for (int i = 0; i < count; i++)
        {
            NinjaKind k = NinjaKind.Blade;
            if (wave >= 2 && i % 3 == 2) k = NinjaKind.Thrower;
            if (wave >= 3 && i % 5 == 4) k = NinjaKind.Elite;
            Spawn(k);
            pendingSpawns--;
            yield return new WaitForSeconds(0.6f);
        }
    }

    void Spawn(NinjaKind k)
    {
        var t = Terrain.activeTerrain;
        Vector3 pos = player.transform.position;
        for (int tries = 0; tries < 20; tries++)
        {
            float a = Random.Range(0, Mathf.PI * 2), r = Random.Range(16f, 26f);
            pos = player.transform.position + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            pos.y = t.SampleHeight(pos) + t.transform.position.y;
            if (pos.y > World.WaterLevel + 0.3f && !Physics.CheckSphere(pos + Vector3.up, 0.6f, ~(1 << World.CharacterLayer), QueryTriggerInteraction.Ignore)) break;
        }
        var prefab = k == NinjaKind.Elite ? elitePrefab : k == NinjaKind.Thrower ? throwerPrefab : bladePrefab;
        Vector3 heading = Vector3.ProjectOnPlane(player.transform.position - pos, Vector3.up);
        var go = Instantiate(prefab, pos + Vector3.up * 0.1f, Quaternion.LookRotation(heading));
        go.SetActive(true);
        Fx.Smoke(pos + Vector3.up);
        ninjas.Add(go.GetComponent<Ninja>());
    }

    public bool TryTakeAttackToken(Ninja n)
    {
        attackers.RemoveWhere(a => !a || a.health.Dead);
        if (attackers.Contains(n)) return true;
        if (attackers.Count >= 2 + wave / 3) return false;
        attackers.Add(n); return true;
    }
    public void ReleaseAttackToken(Ninja n) { attackers.Remove(n); }

    public void OnNinjaKilled(Ninja n)
    {
        kills++;
        attackers.Remove(n);
        ninjas.Remove(n);
        if (Random.value < (n.kind == NinjaKind.Elite ? 1f : 0.3f))
        {
            var p = Instantiate(pickupPrefab, n.transform.position + Vector3.up * 0.8f, Quaternion.identity);
            p.SetActive(true);
        }
        if (ninjas.Count == 0 && pendingSpawns == 0 && playing) { hud.Banner("WAVE CLEARED"); StartCoroutine(NextWave(3f)); }
    }

    public void GameOver()
    {
        playing = false;
        if (kills > best) { best = kills; PlayerPrefs.SetInt("best", best); }
        hud.ShowGameOver(kills, wave, best);
        if (DemoBot.Enabled) StartCoroutine(Restart());
    }
    IEnumerator Restart() { yield return new WaitForSeconds(4f); StartGame(); }

    public void Haptic()
    {
        if (hapticCooldown > Time.unscaledTime) return;
        hapticCooldown = Time.unscaledTime + 0.15f;
#if UNITY_IOS && !UNITY_EDITOR
        Handheld.Vibrate();
#endif
    }

    void Update()
    {
        if (!playing) return;
        if (hud.joystick) player.moveInput = hud.joystick.Value;
        player.lookInput = hud.lookPad ? hud.lookPad.ConsumeDelta() : Vector2.zero;
        if (hud.attack.Pressed) player.QueueAttack(AttackButton.Light);
        if (hud.heavy.Pressed) player.QueueAttack(AttackButton.Heavy);
        if (hud.roll.Pressed) player.QueueDodge();
        if (hud.jump && hud.jump.Pressed) player.jumpPressed = true;
#if UNITY_EDITOR || UNITY_STANDALONE
        var k = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
        if (k != Vector2.zero) player.moveInput = k;
        if (Input.GetKeyDown(KeyCode.J)) player.QueueAttack(AttackButton.Light);
        if (Input.GetKeyDown(KeyCode.K)) player.QueueAttack(AttackButton.Heavy);
        if (Input.GetKeyDown(KeyCode.L)) player.QueueDodge();
        if (Input.GetKeyDown(KeyCode.Alpha1)) player.SelectStyle(FightingStyle.Unarmed);
        if (Input.GetKeyDown(KeyCode.Alpha2)) player.SelectStyle(FightingStyle.Sword);
        if (Input.GetKeyDown(KeyCode.Alpha3)) player.SelectStyle(FightingStyle.Nunchaku);
        if (Input.GetKeyDown(KeyCode.Space)) player.jumpPressed = true;
#endif
        hud.UpdateCombat(player);
        hud.UpdateStats(player.health.current / player.health.max, kills, wave, player, ninjas);
    }
}
