import React, { useEffect, useState } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { Check } from 'lucide-react';
import toast from 'react-hot-toast';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading } from '../../components/adherent/Parts';
import { EFFORT, longDay } from '../../components/adherent/week';
import Button from '../../components/ui/Button';
import { mySpaceService } from '../../services/mySpace.service';
import type { Effort, MyExercise, MySessionDetail, SetLog } from '../../services/mySpace.service';
import { API_URL } from '../../services/session';
import { getYouTubeEmbedUrl } from '../../utils/video';
import axios from 'axios';

interface SetEntry { weight: string; reps: string; done: boolean }
/** Séance commencée, gardée dans le navigateur : recharger la page ou verrouiller le téléphone ne perd rien. */
interface Draft { startedAt: number; lastAt: number; index: number; sets: SetEntry[][] }

const draftKey = (id: number) => `coachflow-session-${id}`;

const newDraft = (exercises: MyExercise[]): Draft => ({
    startedAt: Date.now(),
    lastAt: Date.now(),
    index: 0,
    sets: exercises.map(e => Array.from({ length: Math.max(1, e.sets) }, () => ({
        weight: e.lastWeightKg == null ? '' : String(e.lastWeightKg).replace('.', ','), reps: String(e.reps || ''), done: false,
    }))),
});

const readDraft = (session: MySessionDetail): Draft | null => {
    try {
        const draft = JSON.parse(localStorage.getItem(draftKey(session.id)) ?? 'null') as Draft | null;
        // Le coach a pu changer la séance entre-temps : un brouillon qui ne correspond plus est abandonné.
        const fits = draft?.sets.length === session.exercises.length
            && draft.sets.every((s, i) => s.length === Math.max(1, session.exercises[i].sets));
        return fits && draft ? draft : null;
    } catch {
        return null;
    }
};

const numberIn = (text: string, max: number): number | undefined => {
    const value = parseFloat(text.replace(',', '.'));
    return Number.isFinite(value) && value >= 0 && value <= max ? value : undefined;
};

const kg = (value: number) => `${String(value).replace('.', ',')} kg`;
const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

const Video: React.FC<{ exercise: MyExercise }> = ({ exercise }) => {
    const embed = getYouTubeEmbedUrl(exercise.videoUrl);
    if (embed) return <div className="adh-video"><iframe src={embed} title={`Vidéo : ${exercise.name}`} allow="encrypted-media; picture-in-picture" allowFullScreen /></div>;
    if (exercise.videoUrl?.startsWith('/')) return <div className="adh-video"><video src={`${API_URL}${exercise.videoUrl}`} controls playsInline /></div>;
    return null;
};

const RestTimer: React.FC<{ until: number; onEnd: () => void }> = ({ until, onEnd }) => {
    const [left, setLeft] = useState(() => Math.ceil((until - Date.now()) / 1000));
    useEffect(() => {
        const timer = setInterval(() => setLeft(Math.ceil((until - Date.now()) / 1000)), 250);
        return () => clearInterval(timer);
    }, [until]);
    useEffect(() => { if (left <= 0) onEnd(); }, [left, onEnd]);
    return (
        <div className="adh-rest">
            <span>Repos <strong role="timer">{clock(Math.max(0, left))}</strong></span>
            <button type="button" onClick={onEnd}>Passer</button>
        </div>
    );
};

const SessionPage: React.FC = () => {
    const id = Number(useParams().id);
    const start = !!(useLocation().state as { start?: boolean } | null)?.start;
    const [session, setSession] = useState<MySessionDetail | null>(null);
    const [loadError, setLoadError] = useState<'' | 'missing' | 'network'>('');
    const [attempt, setAttempt] = useState(0);
    const [draft, setDraft] = useState<Draft | null>(null);
    const [restUntil, setRestUntil] = useState(0);
    const [confirming, setConfirming] = useState(false);
    const [busy, setBusy] = useState(false);
    const [effort, setEffort] = useState<Effort>();
    const [note, setNote] = useState('');
    const [sent, setSent] = useState(false);

    useEffect(() => {
        let ignore = false;
        mySpaceService.getSession(id)
            .then(data => {
                if (ignore) return;
                setSession(data);
                setEffort(data.effort);
                setNote(data.note ?? '');
                setSent(!!data.effort || !!data.note);
                if (!data.done && data.canEdit) setDraft(readDraft(data) ?? (start && data.exercises.length ? newDraft(data.exercises) : null));
            })
            .catch(err => { if (!ignore) setLoadError(axios.isAxiosError(err) && err.response?.status === 404 ? 'missing' : 'network'); });
        return () => { ignore = true; };
    }, [id, start, attempt]);

    useEffect(() => {
        if (draft) localStorage.setItem(draftKey(id), JSON.stringify(draft));
    }, [draft, id]);

    const endRest = React.useCallback(() => setRestUntil(0), []);

    if (loadError === 'network') return (
        <AdherentLayout title="Séance"><LoadError onRetry={() => { setLoadError(''); setAttempt(a => a + 1); }} /></AdherentLayout>
    );
    if (loadError) return (
        <AdherentLayout title="Séance introuvable">
            <section className="adh-card adh-empty">
                <p className="adh-muted">Elle a peut-être été déplacée ou retirée par ton coach.</p>
                <Link className="adh-link" to="/espace/programme">Voir mon programme</Link>
            </section>
        </AdherentLayout>
    );
    if (!session) return <AdherentLayout title="Séance"><Loading /></AdherentLayout>;

    const finish = async () => {
        if (!draft) return;
        // Terminer longtemps après la dernière série (oubli) : la durée s'arrête à la dernière série.
        const end = Date.now() - draft.lastAt > 30 * 60_000 ? draft.lastAt : Date.now();
        const minutes = Math.min(600, Math.max(1, Math.round((end - draft.startedAt) / 60_000)));
        const counts = new Map<number, number>();
        const sets: Omit<SetLog, 'exerciseName'>[] = [];
        draft.sets.forEach((entries, i) => entries.forEach(entry => {
            // Même exercice deux fois dans la séance : la numérotation continue.
            const exerciseTemplateId = session.exercises[i].exerciseTemplateId;
            const setNumber = (counts.get(exerciseTemplateId) ?? 0) + 1;
            counts.set(exerciseTemplateId, setNumber);
            const reps = numberIn(entry.reps, 999);
            if (entry.done) sets.push({ exerciseTemplateId, setNumber, weightKg: numberIn(entry.weight, 999), reps: reps == null ? undefined : Math.round(reps) });
        }));

        setBusy(true);
        try {
            await mySpaceService.finishSession(id, minutes, sets);
            localStorage.removeItem(draftKey(id));
            setDraft(null);
            setRestUntil(0);
            setSession({
                ...session, done: true, durationMinutes: minutes,
                sets: sets.map(s => ({ ...s, exerciseName: session.exercises.find(e => e.exerciseTemplateId === s.exerciseTemplateId)?.name ?? '' })),
            });
            window.scrollTo(0, 0);
        } catch {
            toast.error('La séance n’a pas pu être enregistrée. Tes séries sont gardées, réessaie.');
        } finally {
            setBusy(false);
        }
    };

    const sendFeedback = async (e: React.FormEvent) => {
        e.preventDefault();
        setBusy(true);
        try {
            await mySpaceService.sendFeedback(id, effort, note);
            setSent(true);
        } catch {
            toast.error('Ton retour n’a pas pu être envoyé. Réessaie.');
        } finally {
            setBusy(false);
        }
    };

    // ───────────── Séance terminée ─────────────
    if (session.done) {
        const exercises = [...new Set(session.sets.map(s => s.exerciseTemplateId))];
        return (
            <AdherentLayout title={session.name} subtitle={`Faite, ${longDay(new Date(session.date)).toLowerCase()}`}>
                <div className="adh-stats">
                    {session.durationMinutes != null && <div className="adh-card"><strong>{session.durationMinutes} min</strong><span>Durée</span></div>}
                    <div className="adh-card"><strong>{exercises.length}</strong><span>Exercice{exercises.length > 1 ? 's' : ''}</span></div>
                    <div className="adh-card"><strong>{session.sets.length}</strong><span>Série{session.sets.length > 1 ? 's' : ''}</span></div>
                </div>
                <div className="adh-columns">
                    {session.canEdit && (
                        <form className="adh-card adh-feedback" onSubmit={sendFeedback}>
                            <h2>Raconte à ton coach</h2>
                            <fieldset>
                                <legend>Comment était la séance ?</legend>
                                <div className="adh-choices">
                                    {(Object.keys(EFFORT) as Effort[]).map(key => (
                                        <button key={key} type="button" aria-pressed={effort === key} onClick={() => { setEffort(key); setSent(false); }}>{EFFORT[key]}</button>
                                    ))}
                                </div>
                            </fieldset>
                            <label htmlFor="session-note">Un commentaire (facultatif)</label>
                            <textarea id="session-note" rows={4} maxLength={500} value={note} onChange={e => { setNote(e.target.value); setSent(false); }} />
                            {sent
                                ? <p className="adh-sent" role="status"><Check size={18} aria-hidden /> Envoyé à ton coach</p>
                                : <Button type="submit" size="lg" fullWidth isLoading={busy} disabled={!effort && !note.trim()}>Envoyer à mon coach</Button>}
                        </form>
                    )}
                    <section className="adh-card">
                        <h2>Ce que tu as fait</h2>
                        {exercises.length === 0 && <p className="adh-muted">Aucune série notée.</p>}
                        <ul className="adh-done">
                            {exercises.map(key => {
                                const sets = session.sets.filter(s => s.exerciseTemplateId === key);
                                return (
                                    <li key={key}>
                                        <strong>{sets[0].exerciseName}</strong>
                                        <span className="adh-muted">
                                            {sets.map(s => [s.reps != null && `${s.reps} rép.`, s.weightKg != null && kg(s.weightKg)].filter(Boolean).join(' à ') || 'faite').join(', ')}
                                        </span>
                                    </li>
                                );
                            })}
                        </ul>
                    </section>
                </div>
                <Link className="adh-link" to="/espace">Retour à l’accueil</Link>
            </AdherentLayout>
        );
    }

    // ───────────── Avant de commencer ─────────────
    if (!draft) return (
        <AdherentLayout title={session.name}
            subtitle={[longDay(new Date(session.date)), session.time, session.estimatedMinutes && `${session.estimatedMinutes} min`].filter(Boolean).join(' · ')}>
            <section className="adh-card">
                {session.description && <p>{session.description}</p>}
                {session.exercises.length === 0 ? <p className="adh-muted">Ton coach n’a pas encore ajouté d’exercice à cette séance.</p> : (
                    <>
                        <ol className="adh-done">
                            {session.exercises.map((e, i) => <li key={i} className="adh-card__head"><strong>{e.name}</strong><span className="adh-muted">{e.sets} × {e.reps}</span></li>)}
                        </ol>
                        <Button size="lg" fullWidth onClick={() => setDraft(newDraft(session.exercises))}>Commencer la séance</Button>
                    </>
                )}
            </section>
        </AdherentLayout>
    );

    // ───────────── Séance en cours ─────────────
    const index = Math.min(draft.index, session.exercises.length - 1);
    const exercise = session.exercises[index];
    const next = session.exercises[index + 1];
    const remaining = draft.sets.flat().filter(s => !s.done).length;
    const go = (to: number) => { setDraft({ ...draft, index: to }); setConfirming(false); window.scrollTo(0, 0); };

    const change = (setIndex: number, values: Partial<SetEntry>) => setDraft({
        ...draft,
        sets: draft.sets.map((entries, i) => (i === index ? entries.map((s, j) => (j === setIndex ? { ...s, ...values } : s)) : entries)),
    });
    const toggle = (setIndex: number) => {
        const done = !draft.sets[index][setIndex].done;
        const { weight } = draft.sets[index][setIndex];
        // Le poids d'une série faite est repris dans les suivantes encore vides : moins de saisie en salle.
        const fill = (s: SetEntry, j: number) => (done && j > setIndex && !s.weight ? { ...s, weight } : s);
        setDraft({
            ...draft,
            lastAt: done ? Date.now() : draft.lastAt,
            sets: draft.sets.map((entries, i) => (i === index ? entries.map((s, j) => (j === setIndex ? { ...s, done } : fill(s, j))) : entries)),
        });
        const last = !next && draft.sets[index].every((s, j) => j === setIndex || s.done);
        setRestUntil(done && !last && exercise.restSeconds > 0 ? Date.now() + exercise.restSeconds * 1000 : 0);
        setConfirming(false);
    };

    return (
        <AdherentLayout title={exercise.name} subtitle={`${session.name} · exercice ${index + 1} sur ${session.exercises.length}`}>
            <div className="adh-segments" aria-hidden>
                {draft.sets.map((entries, i) => <i key={i} className={entries.every(s => s.done) ? 'is-done' : i === index ? 'is-current' : ''} />)}
            </div>
            <div className="adh-columns">
                <section className="adh-meals">
                    <Video key={index} exercise={exercise} />
                    {exercise.notes && <div className="adh-note"><strong>Consigne de ton coach</strong><p>{exercise.notes}</p></div>}
                    {exercise.instructions && <details className="adh-card"><summary>Comment faire l’exercice</summary><p>{exercise.instructions}</p></details>}
                </section>
                <section className="adh-card">
                    <div className="adh-card__head">
                        <h2>{exercise.sets} séries de {exercise.reps}</h2>
                        {exercise.lastWeightKg != null && <span className="adh-muted">Dernière fois : {kg(exercise.lastWeightKg)}</span>}
                    </div>
                    <table className="adh-sets">
                        <thead><tr><th scope="col">Série</th><th scope="col">Poids (kg)</th><th scope="col">Rép.</th><th scope="col">Faite</th></tr></thead>
                        <tbody>
                            {draft.sets[index].map((s, i) => (
                                <tr key={i} className={s.done ? 'is-done' : ''}>
                                    <th scope="row">{i + 1}</th>
                                    <td><input inputMode="decimal" maxLength={6} aria-label={`Poids de la série ${i + 1}, en kg`} value={s.weight}
                                        onChange={e => change(i, { weight: e.target.value.replace(/[^\d.,]/g, '') })} /></td>
                                    <td><input inputMode="numeric" maxLength={3} aria-label={`Répétitions de la série ${i + 1}`} value={s.reps}
                                        onChange={e => change(i, { reps: e.target.value.replace(/\D/g, '') })} /></td>
                                    <td><button type="button" aria-pressed={s.done} aria-label={`Série ${i + 1} faite`} onClick={() => toggle(i)}><Check size={20} aria-hidden /></button></td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    {restUntil > 0 && <RestTimer key={restUntil} until={restUntil} onEnd={endRest} />}
                    <div className="adh-actions">
                        <Button variant="secondary" size="lg" disabled={index === 0} onClick={() => go(index - 1)}>Précédent</Button>
                        {next && <Button size="lg" onClick={() => go(index + 1)}>Suivant</Button>}
                    </div>
                    {next && <p className="adh-muted">Ensuite : {next.name}, {next.sets} × {next.reps}</p>}
                    {confirming ? (
                        <div className="adh-note" role="alert">
                            <p>{remaining === 1 ? 'Il reste 1 série non cochée.' : `Il reste ${remaining} séries non cochées.`} Elle{remaining > 1 ? 's' : ''} ne ser{remaining > 1 ? 'ont' : 'a'} pas enregistrée{remaining > 1 ? 's' : ''}.</p>
                            <div className="adh-actions">
                                <Button variant="secondary" disabled={busy} onClick={() => setConfirming(false)}>Continuer</Button>
                                <Button isLoading={busy} onClick={finish}>Terminer quand même</Button>
                            </div>
                        </div>
                    ) : (
                        <Button variant={remaining ? 'secondary' : 'primary'} size="lg" fullWidth isLoading={busy}
                            onClick={() => (remaining ? setConfirming(true) : finish())}>Terminer la séance</Button>
                    )}
                </section>
            </div>
        </AdherentLayout>
    );
};

export default SessionPage;
