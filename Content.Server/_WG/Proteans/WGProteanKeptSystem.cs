using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Temperature.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The kept Protean: a stapled Protean in a harness (<see cref="WGProteanKeptHarnessComponent"/>) that works as a
/// plain modsuit for whoever wears it. It eats, runs thin and collapses like any Protean, is fed only by its wearer,
/// and never acts. A player Protean can pull the staple from a collapsed one nobody wears, which makes it a ghost role
/// and ends the purchase (<see cref="WGProteanKeptFreedEvent"/>). Its sounds and barks are in the Voice partial,
/// reaching for it in the Reach one and loosening the staple in the Loosen one.
/// </summary>
public sealed partial class WGProteanKeptSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanCollapseSystem _collapse = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    /// <summary>Mass at or below which a kept Protean has starved and collapses.</summary>
    private const float StarvedMass = 0.01f;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanKeptHarnessComponent, MapInitEvent>(OnHarnessMapInit);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, WGProteanKeptFreeDoAfterEvent>(OnFreeDoAfter);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, WGProteanKeptReachDoAfterEvent>(OnReachDoAfter);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, WGProteanKeptLoosenDoAfterEvent>(OnLoosenDoAfter);
        SubscribeLocalEvent<WGProteanKeptHarnessComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnWearerHurt);
        SubscribeLocalEvent<WGProteanComponent, GetVerbsEvent<InnateVerb>>(OnProteanVerbs);
        SubscribeLocalEvent<WGProteanKeptComponent, MapInitEvent>(OnKeptMapInit);
        SubscribeLocalEvent<WGProteanKeptComponent, WGProteanSlackEvent>(OnSlack);
        SubscribeLocalEvent<WGProteanKeptComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<WGProteanKeptComponent, WGProteanCollapsingEvent>(OnCollapsing);
        SubscribeLocalEvent<WGProteanKeptComponent, WGProteanFedEvent>(OnFed);
    }

    /// <summary>Spawns the kept Protean into the harness's rider slot.</summary>
    private void OnHarnessMapInit(Entity<WGProteanKeptHarnessComponent> ent, ref MapInitEvent args)
    {
        var rider = _container.EnsureContainer<ContainerSlot>(ent, WGProteanWornComponent.RiderContainer);
        if (rider.ContainedEntity != null)
            return;

        var mob = SpawnInContainerOrDrop(ent.Comp.Kept, ent, WGProteanWornComponent.RiderContainer);
        var kept = EnsureComp<WGProteanKeptComponent>(mob);
        kept.Harness = ent;
        Dirty(mob, kept);

        var harness = EnsureComp<WGProteanHarnessComponent>(ent);
        harness.Protean = mob;
        Dirty(ent, harness);
    }

    /// <summary>A serial for a name, until it is known whose it is, and every consent toggle off: it has no mind to give one.</summary>
    private void OnKeptMapInit(Entity<WGProteanKeptComponent> ent, ref MapInitEvent args)
    {
        SetSerial(ent, _random.Next(1000, 10000));

        var consent = EnsureComp<ConsentComponent>(ent);
        foreach (var toggle in _proto.EnumeratePrototypes<ConsentTogglePrototype>())
        {
            consent.ConsentSettings.Toggles[toggle.ID] = "off";
        }

        Dirty(ent, consent);

        // Sealed in the harness: a contained mob otherwise feels the air of the tile under it, and vacuum would wear it down.
        EnsureComp<PressureImmunityComponent>(ent);
        EnsureComp<TemperatureImmunityComponent>(ent);
        ScheduleIdle(ent);
    }

    private void SetSerial(Entity<WGProteanKeptComponent> ent, int serial)
    {
        _meta.SetEntityName(ent, Loc.GetString(ent.Comp.SerialName, ("serial", serial.ToString())));
    }

    /// <summary>Gives the kept Protean in a harness the serial its buyer knows it by.</summary>
    public void SetSerial(EntityUid harness, int serial)
    {
        if (CompOrNull<WGProteanHarnessComponent>(harness)?.Protean is { } mob && TryComp(mob, out WGProteanKeptComponent? kept))
            SetSerial((mob, kept), serial);
    }

    /// <summary>The wearer becomes the harness's host, which lets them feed it through the harness.</summary>
    private void OnEquipped(Entity<WGProteanKeptHarnessComponent> ent, ref GotEquippedEvent args)
    {
        if (_doAfter.IsRunning(ent.Comp.Loosening))
            _doAfter.Cancel(ent.Comp.Loosening);

        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Protean is not { } mob || mob == args.Equipee)
            return;

        harness.Host = args.Equipee;
        Dirty(ent, harness);
        if (TryComp(mob, out WGProteanKeptComponent? kept))
        {
            ScheduleIdle((mob, kept));
            React((mob, kept), WGProteanKeptReaction.Worn);
        }
    }

    private void OnUnequipped(Entity<WGProteanKeptHarnessComponent> ent, ref GotUnequippedEvent args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Host != args.Equipee)
            return;

        harness.Host = null;
        Dirty(ent, harness);
        if (TryComp(harness.Protean, out WGProteanKeptComponent? kept))
        {
            kept.InVacuum = false;
            React((harness.Protean.Value, kept), WGProteanKeptReaction.TakenOff);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;

        // Collapsing raises events on the mob; nothing here is added or removed on the harness.
        var harnesses = new List<(Entity<WGProteanKeptHarnessComponent> Kept, WGProteanHarnessComponent Harness, ModSuitComponent Suit)>();
        var query = EntityQueryEnumerator<WGProteanKeptHarnessComponent, WGProteanHarnessComponent, ModSuitComponent>();
        while (query.MoveNext(out var uid, out var keptHarness, out var harness, out var suit))
        {
            harnesses.Add(((uid, keptHarness), harness, suit));
        }

        foreach (var (keptHarness, harness, suit) in harnesses)
        {
            if (harness.Protean is not { } mob
                || TerminatingOrDeleted(mob)
                || !TryComp(mob, out WGProteanKeptComponent? kept)
                || !TryComp(mob, out WGNanomassComponent? nanomass))
                continue;

            UpdateKept(keptHarness, (keptHarness.Owner, suit), (mob, kept, nanomass), now);
        }
    }

    /// <summary>Upkeep by whether the plates are out, starvation, and what it notices about its wearer.</summary>
    private void UpdateKept(Entity<WGProteanKeptHarnessComponent> keptHarness, Entity<ModSuitComponent> suit,
        Entity<WGProteanKeptComponent, WGNanomassComponent> mob, TimeSpan now)
    {
        // Whoever was loosening the staple may have gone without a word.
        if (keptHarness.Comp.Loosening != null && !_doAfter.IsRunning(keptHarness.Comp.Loosening))
            StopLoosening(keptHarness);

        // Collapsed: the suit stays off and the plates in until it is fed back up.
        var kept = mob.Comp1;
        if (HasComp<WGProteanDormantComponent>(mob))
        {
            kept.Collapsed = true;
            kept.ThinSince = null;
            if (suit.Comp.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate(suit, false);
            _modSuit.RetractAll(suit);
            return;
        }

        if (kept.Collapsed)
        {
            kept.Collapsed = false;
            React((mob.Owner, kept), WGProteanKeptReaction.Reform, force: true);
        }

        if (!mob.Comp2.Thin)
            kept.ThinSince = null;
        else
            kept.ThinSince ??= now;

        var mass = _nanomass.GetMass(mob);
        if (mass <= StarvedMass)
        {
            Starve(keptHarness, (mob.Owner, kept), suit.Comp.Wearer, now);
            return;
        }

        // Full upkeep with the plates out, a sixteenth with them stowed.
        var stowed = !_modSuit.GetDeployedParts(suit).Any();
        if (mob.Comp2.Pooled != stowed)
        {
            mob.Comp2.Pooled = stowed;
            Dirty(mob.Owner, mob.Comp2);
        }

        var wearer = suit.Comp.Wearer;
        var hungry = mass < kept.HungryMass;
        if (hungry && !kept.Hungry)
        {
            if (wearer is { } told)
                _popup.PopupEntity(Loc.GetString("wg-protean-kept-hungry"), told, told, PopupType.Medium);
            React((mob.Owner, kept), WGProteanKeptReaction.Hungry);
        }

        if (kept.Hungry != hungry)
        {
            kept.Hungry = hungry;
            Dirty(mob.Owner, kept);
        }

        if (mob.Comp2.Thin && !kept.Thin)
            React((mob.Owner, kept), WGProteanKeptReaction.Thin);
        kept.Thin = mob.Comp2.Thin;

        if (wearer is not { } who)
            return;

        if (now >= kept.NextEnvironment)
        {
            kept.NextEnvironment = now + kept.EnvironmentInterval;
            var pressure = _atmos.GetContainingMixture(who, excite: false)?.Pressure ?? 0f;
            var vacuum = pressure < kept.VacuumPressure;
            if (vacuum && !kept.InVacuum)
                React((mob.Owner, kept), WGProteanKeptReaction.Vacuum);
            kept.InVacuum = vacuum;
        }

        if (now >= kept.NextIdle)
        {
            ScheduleIdle((mob.Owner, kept));
            React((mob.Owner, kept), WGProteanKeptReaction.Idle);
        }
    }

    /// <summary>
    /// Collapses a kept Protean that ran out of mass. It counts as neglect if it had been thin for
    /// <see cref="WGProteanKeptHarnessComponent.NeglectTime"/>, unless whoever wears it, or wore it last, isn't its owner,
    /// so neither an EMP, a beating nor a thief counts.
    /// </summary>
    private void Starve(Entity<WGProteanKeptHarnessComponent> keptHarness, Entity<WGProteanKeptComponent> mob, EntityUid? wearer, TimeSpan now)
    {
        var thin = now - (mob.Comp.ThinSince ?? now);
        if (!_collapse.TryCollapse(mob))
            return;

        var attempt = new WGProteanKeptNeglectAttemptEvent(wearer, thin < keptHarness.Comp.NeglectTime);
        RaiseLocalEvent(keptHarness, ref attempt);
        if (attempt.Cancelled)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.Low,
                $"bonded Protean {ToPrettyString(mob.Owner):protean} in {ToPrettyString(keptHarness.Owner):harness} ran out of mass, {thin.TotalSeconds:F0} s after running thin, worn by {ToPrettyString(wearer):wearer}; not counted as neglect");
            return;
        }

        keptHarness.Comp.NeglectCollapses++;
        Dirty(keptHarness);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"bonded Protean {ToPrettyString(mob.Owner):protean} in {ToPrettyString(keptHarness.Owner):harness} starved; neglect collapses now {keptHarness.Comp.NeglectCollapses}");

        var ev = new WGProteanKeptNeglectedEvent(mob, keptHarness.Comp.NeglectCollapses);
        RaiseLocalEvent(keptHarness, ref ev);
    }

    /// <summary>Running thin or an EMP: the suit goes off, and thin drops the plates.</summary>
    private void OnSlack(Entity<WGProteanKeptComponent> ent, ref WGProteanSlackEvent args)
    {
        if (_harness.GetHarness(ent) is not { } harness)
            return;

        Entity<ModSuitComponent> suit = (harness.Owner, harness.Comp2);
        if (suit.Comp.State != ModSuitState.Inactive)
            _modSuit.ForceDeactivate(suit, false);

        if (args.DropPlates && _modSuit.RetractAll(suit) && suit.Comp.Wearer is { } wearer)
            _popup.PopupEntity(Loc.GetString("wg-protean-kept-plates-drop"), wearer, wearer, PopupType.MediumCaution);
    }

    /// <summary>Its own notice goes to nobody, so the wearer hears about a pulse at their cursor, clear of the plates' one.</summary>
    private void OnEmp(Entity<WGProteanKeptComponent> ent, ref EmpPulseEvent args)
    {
        if (!HasComp<WGProteanDormantComponent>(ent) && CompOrNull<ModSuitComponent>(ent.Comp.Harness)?.Wearer is { } wearer)
            _popup.PopupCursor(Loc.GetString("wg-protean-kept-emp"), wearer, PopupType.MediumCaution);
    }

    private void OnCollapsing(Entity<WGProteanKeptComponent> ent, ref WGProteanCollapsingEvent args)
    {
        React(ent, WGProteanKeptReaction.Collapse, force: true);
    }

    private void OnFed(Entity<WGProteanKeptComponent> ent, ref WGProteanFedEvent args)
    {
        React(ent, WGProteanKeptReaction.Fed);
    }

    /// <summary>It notices its wearer being hurt, whether or not the plates stop it.</summary>
    private void OnWearerHurt(Entity<WGProteanKeptHarnessComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness)
            || !TryComp(harness.Protean, out WGProteanKeptComponent? kept)
            || HasComp<WGProteanDormantComponent>(harness.Protean))
            return;

        var harm = args.Args.OriginalDamage.DamageDict.Values.Where(v => v > FixedPoint2.Zero).Sum(v => v.Float());
        if (harm >= kept.HurtThreshold)
            React((harness.Protean.Value, kept), WGProteanKeptReaction.WearerHurt);
    }

    /// <summary>How full it is, that it is stapled, and to another Protean, that it is awake in there.</summary>
    private void OnExamined(Entity<WGProteanKeptHarnessComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Protean is not { } mob || TerminatingOrDeleted(mob))
            return;

        args.PushMarkup(Loc.GetString("wg-protean-kept-examine-staple"));
        var mass = _nanomass.GetMass(mob);
        var seed = _nanomass.GetSeed(mob);
        var collapsed = HasComp<WGProteanDormantComponent>(mob);
        if (collapsed)
        {
            var reform = CompOrNull<WGProteanSeedComponent>(seed?.Owner)?.ReformMass ?? 40f;
            var percent = (int) Math.Clamp(mass / reform * 100f, 0f, 100f);
            args.PushMarkup(Loc.GetString("wg-protean-kept-examine-collapsed", ("percent", percent)));
        }
        else
        {
            var max = Math.Max(seed?.Comp.MaxCharge ?? 100f, 1f);
            var percent = (int) Math.Clamp(mass / max * 100f, 0f, 100f);
            var thin = TryComp(mob, out WGNanomassComponent? nanomass) && nanomass.Thin;
            args.PushMarkup(Loc.GetString(thin ? "wg-protean-kept-examine-thin" : "wg-protean-kept-examine-mass", ("percent", percent)));
        }

        if (ent.Comp.Loosening != null)
            args.PushMarkup(Loc.GetString("wg-protean-kept-examine-loosening"));

        if (HasComp<WGProteanWearableComponent>(args.Examiner))
            args.PushMarkup(Loc.GetString(CanFree(ent, out _) ? "wg-protean-kept-examine-protean-free" : "wg-protean-kept-examine-protean"));
    }

    /// <summary>
    /// Reaching for the kept Protean, its wearer's hush, and a player Protean's way to loosen the staple of one nobody
    /// wears and pull it once it has collapsed.
    /// </summary>
    private void OnVerbs(Entity<WGProteanKeptHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        AddReachVerb(ent, ref args);
        AddHushVerb(ent, ref args);
        if (!HasComp<WGProteanWearableComponent>(args.User) || HasComp<WGProteanDormantComponent>(args.User))
            return;

        AddLoosenVerb(ent, ref args);
        if (!CanFree(ent, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-kept-free-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
            Act = () => StartFree(ent, user),
        });
    }

    /// <summary>Whether the staple can come out: the kept Protean has collapsed and nobody wears the harness.</summary>
    public bool CanFree(Entity<WGProteanKeptHarnessComponent> ent, out EntityUid mob)
    {
        mob = default;
        if (!TryComp(ent, out WGProteanHarnessComponent? harness)
            || harness.Protean is not { } kept
            || TerminatingOrDeleted(kept)
            || !HasComp<WGProteanKeptComponent>(kept)
            || !HasComp<WGProteanDormantComponent>(kept)
            || CompOrNull<ModSuitComponent>(ent)?.Wearer != null)
            return false;

        mob = kept;
        return true;
    }

    /// <summary>Starts pulling the staple, over <see cref="WGProteanKeptHarnessComponent.FreeTime"/>.</summary>
    public bool StartFree(Entity<WGProteanKeptHarnessComponent> ent, EntityUid user)
    {
        if (!CanFree(ent, out _))
            return false;

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.FreeTime, new WGProteanKeptFreeDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-kept-free-start", ("user", Identity.Entity(user, EntityManager))), ent, PopupType.Medium);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(user):player} started freeing the bonded Protean in {ToPrettyString(ent.Owner):harness}");
        return true;
    }

    private void OnFreeDoAfter(Entity<WGProteanKeptHarnessComponent> ent, ref WGProteanKeptFreeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryFree(ent, args.User);
    }

    /// <summary>
    /// Pulls the staple: the kept Protean becomes an ordinary collapsed Protean in its seed, with the player layer and a
    /// ghost role, wearing the harness as its own. Raises <see cref="WGProteanKeptFreedEvent"/> on the harness.
    /// </summary>
    public bool TryFree(Entity<WGProteanKeptHarnessComponent> ent, EntityUid freer)
    {
        if (!CanFree(ent, out var mob)
            || !TryComp(mob, out WGProteanDormantComponent? dormant)
            || !TryComp(ent, out WGProteanHarnessComponent? harness))
            return false;

        var layer = ent.Comp.FreedLayer;
        var roleName = Loc.GetString(ent.Comp.GhostRoleName);
        var roleDescription = Loc.GetString(ent.Comp.GhostRoleDescription);
        var roleRules = Loc.GetString(ent.Comp.GhostRoleRules);

        RemComp<WGProteanKeptComponent>(mob);
        RemComp<PressureImmunityComponent>(mob);
        RemComp<TemperatureImmunityComponent>(mob);
        StopLoosening(ent);
        RemComp<WGProteanKeptHarnessComponent>(ent);
        harness.Host = null;
        harness.MassPerJoule = new WGProteanHarnessComponent().MassPerJoule;
        Dirty(ent, harness);
        _meta.SetEntityName(ent, Loc.GetString("wg-protean-rig-name"));
        _meta.SetEntityDescription(ent, Loc.GetString("wg-protean-rig-desc"));

        if (TryComp(mob, out WGProteanComponent? look))
        {
            look.Accent = WGProteanComponent.DefaultAccent;
            Dirty(mob, look);
        }

        if (TryComp(mob, out WGNanomassComponent? nanomass) && nanomass.Pooled)
        {
            nanomass.Pooled = false;
            Dirty(mob, nanomass);
        }

        _collapse.ReleaseKept((mob, dormant), ent);
        if (_proto.TryIndex(layer, out var proto))
            EntityManager.AddComponents(mob, proto, removeExisting: false);

        var role = EnsureComp<GhostRoleComponent>(mob);
        EnsureComp<GhostTakeoverAvailableComponent>(mob);
        role.RoleName = roleName;
        role.RoleDescription = roleDescription;
        role.RoleRules = roleRules;

        _popup.PopupEntity(Loc.GetString("wg-protean-kept-free-self"), freer, freer, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-protean-kept-free-others", ("user", Identity.Entity(freer, EntityManager))),
            freer, Filter.PvsExcept(freer), true);
        _adminLog.Add(LogType.WGProtean, LogImpact.High,
            $"{ToPrettyString(freer):player} freed bonded Protean {ToPrettyString(mob):protean} from {ToPrettyString(ent.Owner):harness}; it is a ghost role and the harness is its own");

        var ev = new WGProteanKeptFreedEvent(ent, mob, freer);
        RaiseLocalEvent(ent, ref ev, broadcast: true);
        return true;
    }

    /// <summary>
    /// Sets the plate pattern of a kept harness, for loadouts and its buyer's swaps. The suit must be off with its
    /// plates in. Modules that don't fit the new plates are added to <paramref name="dropped"/>.
    /// </summary>
    public bool TrySetPattern(EntityUid harness, ProtoId<ModPatternPrototype> pattern, List<EntityUid>? dropped = null)
    {
        return HasComp<WGProteanKeptHarnessComponent>(harness)
               && TryComp(harness, out ModSuitComponent? suit)
               && _modSuit.TryReplate((harness, suit), pattern, out _, dropped);
    }

    /// <summary>Whether a harness's kept Protean is fed: neither thin nor collapsed.</summary>
    public bool IsFed(EntityUid harness)
    {
        return TryComp(harness, out WGProteanHarnessComponent? comp)
               && comp.Protean is { } mob
               && !HasComp<WGProteanDormantComponent>(mob)
               && TryComp(mob, out WGNanomassComponent? nanomass)
               && !nanomass.Thin
               && _nanomass.GetMass(mob) > StarvedMass;
    }

    /// <summary>The removable modules installed in a kept harness, for saving them between rounds.</summary>
    public List<EntityUid> GetModules(EntityUid harness)
    {
        var modules = new List<EntityUid>();
        if (!HasComp<WGProteanKeptHarnessComponent>(harness) || !TryComp(harness, out ModSuitComponent? suit))
            return modules;

        foreach (var module in suit.ModulesContainer.ContainedEntities)
        {
            if (TryComp(module, out ModModuleComponent? comp) && comp.Removable)
                modules.Add(module);
        }

        return modules;
    }

    private void ScheduleIdle(Entity<WGProteanKeptComponent> ent)
    {
        var min = ent.Comp.IdleMin.TotalSeconds;
        var max = Math.Max(min, ent.Comp.IdleMax.TotalSeconds);
        ent.Comp.NextIdle = _timing.CurTime + TimeSpan.FromSeconds(min + _random.NextDouble() * (max - min));
    }
}
