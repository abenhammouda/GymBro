import React, { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Check, Dumbbell } from 'lucide-react';
import Button from '../components/ui/Button';
import Input from '../components/ui/Input';
import GoogleButton, { AuthDivider, isGoogleSignInEnabled } from '../components/auth/GoogleButton';
import { useAuth } from '../contexts/AuthContext';
import authService from '../services/auth.service';
import { invitationError, invitationErrorCode, invitationService } from '../services/invitation.service';
import type { InvitationDetails, InvitationStatus, MyRelation } from '../services/invitation.service';
import type { AuthFlowError } from '../services/auth.service';
import '../components/auth/GoogleAuth.css';
import './InvitationPage.css';

type Step = 'intro' | 'account' | 'code' | 'confirm' | 'accepted' | 'declined';

const day = (iso: string) => new Date(iso).toLocaleDateString('fr-FR', { day: 'numeric', month: 'long' });
const initials = (name: string) => name.split(/\s+/).map(w => w[0]).join('').slice(0, 2).toUpperCase();
const isOngoing = (r: MyRelation) => r.status === 'Active' || r.status === 'Paused';
const sessionType = () => (localStorage.getItem('authToken') ? localStorage.getItem('userType') : null);

const CLOSED: Record<Exclude<InvitationStatus, 'Pending'>, [string, string]> = {
    Expired: ['Cette invitation a expiré', 'Un lien est valable 7 jours. Demande à ton coach de t’en envoyer un nouveau.'],
    Canceled: ['Cette invitation a été annulée', 'Demande à ton coach de t’en envoyer une nouvelle si besoin.'],
    Declined: ['Cette invitation a été refusée', 'Si tu changes d’avis, demande à ton coach de t’en envoyer une nouvelle.'],
    Accepted: ['Cette invitation a déjà été utilisée', 'Un lien ne sert qu’une fois. Si ce n’était pas toi, préviens ton coach.'],
};

// Les routes de connexion répondent en anglais ; cette page parle français.
const authMessage = (error: unknown): string => {
    const code = (error as AuthFlowError | undefined)?.code;
    if (code === 'google_mismatch') return 'Ce compte est relié à une autre adresse Google.';
    if (code === 'account_disabled') return 'Ce compte est désactivé.';
    if (code === 'email_not_verified') return 'Cette adresse Google n’est pas confirmée. Utilise ton e-mail et un mot de passe.';
    const text = error instanceof Error ? error.message : '';
    if (text.includes('already exists')) return 'Un compte existe déjà avec cet e-mail. Choisis « J’ai déjà un compte ».';
    if (text.includes('Invalid credentials')) return 'E-mail ou mot de passe incorrect.';
    if (text.includes('expired')) return 'Ce code a expiré. Demande un nouveau code.';
    if (text.includes('Invalid verification')) return 'Ce code n’est pas le bon.';
    if (text.includes('No response')) return 'Le serveur ne répond pas. Vérifie ta connexion et réessaie.';
    return 'Une erreur est survenue. Réessaie dans un instant.';
};

const needsCode = (error: unknown) => error instanceof Error && error.message.includes('verify your account');

const InvitationPage: React.FC = () => {
    const { token = '' } = useParams();
    const { setUser } = useAuth();
    const [invitation, setInvitation] = useState<InvitationDetails | null>(null);
    const [loadError, setLoadError] = useState('');
    const [step, setStep] = useState<Step>('intro');
    const [mode, setMode] = useState<'signup' | 'login'>('signup');
    const [form, setForm] = useState({ name: '', email: '', password: '', code: '' });
    const [relations, setRelations] = useState<MyRelation[]>([]);
    const [sharing, setSharing] = useState({ shareMeasures: true, shareSessions: true, sharePhotos: false });
    const [confirmDecline, setConfirmDecline] = useState(false);
    const [codeSentAgain, setCodeSentAgain] = useState(false);
    const [error, setError] = useState('');
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        let ignore = false;
        invitationService.getByToken(token)
            .then(data => {
                if (ignore) return;
                setInvitation(data);
                setForm(f => ({ ...f, name: data.firstName, email: data.email ?? '' }));
            })
            .catch(err => { if (!ignore) setLoadError(invitationError(err)); });
        return () => { ignore = true; };
    }, [token]);

    const set = (e: React.ChangeEvent<HTMLInputElement>) => {
        setForm(f => ({ ...f, [e.target.name]: e.target.value }));
        setError('');
    };

    const run = async (action: () => Promise<void>, message: (e: unknown) => string) => {
        setBusy(true);
        setError('');
        try {
            await action();
        } catch (err) {
            setError(message(err));
        } finally {
            setBusy(false);
        }
    };

    const accept = async (current: MyRelation[], confirmed: boolean) => {
        try {
            const hasPast = current.some(r => r.coachId !== invitation?.coachId);
            await invitationService.accept(token, confirmed, hasPast ? sharing : { shareMeasures: false, shareSessions: false, sharePhotos: false });
            setStep('accepted');
        } catch (err) {
            // La situation a changé entre-temps : on remontre l'état réel.
            if (invitationErrorCode(err) === 'has_active_coach') setRelations(await invitationService.getMyRelations());
            throw err;
        }
    };

    /** Compte adhérent connecté : accepte tout de suite, sauf s'il y a un choix à faire. */
    const continueAsAdherent = async () => {
        const mine = await invitationService.getMyRelations();
        setRelations(mine);
        if (mine.some(r => r.coachId !== invitation?.coachId)) setStep('confirm');
        else await accept(mine, false);
    };

    // Le compte est connecté : une erreur d'invitation ne doit pas ressembler à une erreur de mot de passe.
    const afterSignIn = async () => {
        try {
            await continueAsAdherent();
        } catch (err) {
            setStep('intro');
            throw new Error(invitationError(err), { cause: 'invitation' });
        }
    };
    const signInMessage = (err: unknown) =>
        err instanceof Error && err.cause === 'invitation' ? err.message : authMessage(err);

    const start = () => run(async () => {
        if (sessionType() !== 'Adherent') return setStep('account');
        try {
            await continueAsAdherent();
        } catch (err) {
            // Session terminée : on passe par la connexion.
            if (sessionType() !== 'Adherent') return setStep('account');
            throw err;
        }
    }, invitationError);

    /** Google : connecte le compte s'il existe, le crée sinon. L'invitation dit déjà qu'il s'agit d'un adhérent. */
    const continueWithGoogle = (idToken: string) => run(async () => {
        const session = await authService.googleLogin(idToken, 'Adherent').catch((err: AuthFlowError) => {
            if (err.code !== 'no_account') throw err;
            return authService.googleRegisterAdherent(idToken);
        });
        setUser(session.user);
        await afterSignIn();
    }, signInMessage);

    const submitAccount = (e: React.FormEvent) => {
        e.preventDefault();
        const email = form.email.trim();
        run(async () => {
            try {
                if (mode === 'signup') {
                    await authService.registerAdherent({ name: form.name.trim(), email, password: form.password });
                } else {
                    const session = await authService.login({ emailOrPhone: email, password: form.password, userType: 'Adherent' });
                    setUser(session.user);
                }
            } catch (err) {
                if (!needsCode(err)) throw err;
                // Compte jamais confirmé : le code de l'inscription a pu expirer, on en renvoie un.
                if (mode === 'login') await authService.sendVerificationCode({ emailOrPhone: email, userType: 'Adherent' });
                return setStep('code');
            }
            await afterSignIn();
        }, signInMessage);
    };

    const submitCode = (e: React.FormEvent) => {
        e.preventDefault();
        run(async () => {
            const session = await authService.verifyCode({ emailOrPhone: form.email.trim(), verificationCode: form.code.trim(), userType: 'Adherent' });
            setUser(session.user);
            await afterSignIn();
        }, signInMessage);
    };

    const resend = () => run(async () => {
        await authService.sendVerificationCode({ emailOrPhone: form.email.trim(), userType: 'Adherent' });
        setCodeSentAgain(true);
        setTimeout(() => setCodeSentAgain(false), 60_000);
    }, authMessage);

    const decline = () => run(async () => {
        await invitationService.decline(token);
        setStep('declined');
    }, invitationError);

    const frame = (title: string, subtitle: string, body?: React.ReactNode) => (
        <div className="invitation">
            <main className="invitation__card">
                <div className="invitation__logo"><Dumbbell size={28} aria-hidden /> COACHFLOW</div>
                <div className="invitation__head">
                    <h1>{title}</h1>
                    {subtitle && <p className="invitation__muted">{subtitle}</p>}
                </div>
                {error && <div className="invitation__error" role="alert">{error}</div>}
                {body}
            </main>
        </div>
    );

    if (loadError) return frame('Invitation introuvable', loadError === 'Cette invitation n\'existe pas.'
        ? 'Vérifie que le lien est complet, ou demande à ton coach de te le renvoyer.' : loadError);
    if (!invitation) return frame('Chargement…', '');

    const coachName = invitation.coachName ?? '';
    if (step === 'accepted') return frame('C’est parti !', `Ton suivi avec ${coachName} est enregistré.`,
        <>
            <p className="invitation__sees">Ton coach te voit maintenant dans sa liste. Tes séances et tes repas s’affichent dans ton espace dès qu’il les prévoit.</p>
            <Link className="btn btn--primary btn--lg btn--full-width" to="/espace">Aller dans mon espace</Link>
        </>);
    if (step === 'declined') return frame('Invitation refusée', `Rien n’a été partagé avec ${coachName}.`);
    if (invitation.status !== 'Pending') return frame(...CLOSED[invitation.status]);

    const coachCard = (name: string, detail?: string, picture?: string) => (
        <div className="invitation__coach">
            <span className="invitation__avatar" aria-hidden>{picture ? <img src={picture} alt="" /> : initials(name)}</span>
            <div><strong>{name}</strong>{detail && <span className="invitation__muted">{detail}</span>}</div>
        </div>
    );

    if (step === 'account') return frame(
        mode === 'signup' ? 'Crée ton compte' : 'Connecte-toi',
        `Ton coach ${coachName} sera relié automatiquement.`,
        <>
            {sessionType() === 'Coach' && (
                <div className="invitation__warn">
                    Tu es connecté avec un compte coach. En continuant, tu passes sur ton compte adhérent dans ce navigateur.
                </div>
            )}
            {isGoogleSignInEnabled && (
                <>
                    <GoogleButton text="continue_with" onCredential={continueWithGoogle} />
                    <AuthDivider label="ou" />
                </>
            )}
            <div className="invitation__tabs">
                <button type="button" aria-pressed={mode === 'signup'} onClick={() => { setMode('signup'); setError(''); }}>Créer mon compte</button>
                <button type="button" aria-pressed={mode === 'login'} onClick={() => { setMode('login'); setError(''); }}>J’ai déjà un compte</button>
            </div>
            <form className="invitation__form" onSubmit={submitAccount}>
                {mode === 'signup' && <Input id="inv-name" name="name" label="Prénom et nom" autoComplete="name" value={form.name} onChange={set} fullWidth required />}
                <Input id="inv-email" name="email" type="email" label="E-mail" autoComplete="email" value={form.email} onChange={set} fullWidth required />
                <Input id="inv-password" name="password" type="password" label="Mot de passe" minLength={mode === 'signup' ? 8 : undefined}
                    helperText={mode === 'signup' ? '8 caractères au moins' : undefined}
                    autoComplete={mode === 'signup' ? 'new-password' : 'current-password'} value={form.password} onChange={set} fullWidth required />
                <Button type="submit" size="lg" fullWidth isLoading={busy}>{mode === 'signup' ? 'Créer mon compte' : 'Me connecter'}</Button>
            </form>
            <button type="button" className="invitation__link" onClick={() => { setStep('intro'); setError(''); }}>Retour à l’invitation</button>
        </>);

    if (step === 'code') return frame('Confirme ton e-mail', `Entre le code à 6 chiffres envoyé à ${form.email.trim()}.`,
        <form className="invitation__form" onSubmit={submitCode}>
            <Input id="inv-code" name="code" label="Code" inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]{6}" maxLength={6}
                title="6 chiffres" value={form.code} onChange={set} fullWidth required autoFocus />
            <Button type="submit" size="lg" fullWidth isLoading={busy}>Continuer</Button>
            <button type="button" className="invitation__link" onClick={resend} disabled={busy || codeSentAgain}>
                {codeSentAgain ? 'Nouveau code envoyé' : 'Renvoyer un code'}
            </button>
        </form>);

    if (step === 'confirm') {
        const current = relations.find(r => isOngoing(r) && r.coachId !== invitation.coachId);
        return frame(`${coachName} t’invite`, current ? 'Tu as déjà un coach. Tu ne peux en avoir qu’un à la fois.' : 'Choisis ce que ton nouveau coach pourra voir.',
            <>
                {current && coachCard(current.coachName, 'Ton coach actuel')}
                {coachCard(coachName, 'Nouvelle invitation', invitation.coachPicture)}
                <fieldset className="invitation__share">
                    <legend>De ton suivi précédent, que veux-tu partager ?</legend>
                    {([['shareMeasures', 'Mon poids et mes mesures'], ['shareSessions', 'Mes anciennes séances'], ['sharePhotos', 'Mes photos']] as const).map(([key, label]) => (
                        <label key={key}>
                            <input type="checkbox" checked={sharing[key]} onChange={e => setSharing(s => ({ ...s, [key]: e.target.checked }))} />
                            {label}
                        </label>
                    ))}
                </fieldset>
                <p className="invitation__muted">
                    Tes anciens messages ne sont jamais partagés.{current && ` ${current.coachName} saura que le suivi est terminé, pas qui est ton nouveau coach.`}
                </p>
                <div className="invitation__actions">
                    <Button size="lg" fullWidth isLoading={busy} onClick={() => run(() => accept(relations, !!current), invitationError)}>
                        {current ? `Terminer avec ${current.coachName} et rejoindre ${coachName}` : `Rejoindre ${coachName}`}
                    </Button>
                    <Button variant="secondary" size="lg" fullWidth disabled={busy} onClick={decline}>
                        {current ? `Garder ${current.coachName} et refuser` : 'Refuser'}
                    </Button>
                </div>
                <p className="invitation__muted" style={{ textAlign: 'center' }}>Tu peux aussi fermer cette page et décider plus tard, avant le {day(invitation.expiresAt)}.</p>
            </>);
    }

    return frame(`${invitation.firstName}, ton coach t’attend`, `${coachName} t’invite à suivre ton programme sur CoachFlow.`,
        <>
            {coachCard(coachName, invitation.coachSpecialization, invitation.coachPicture)}
            {invitation.message && <p className="invitation__quote">« {invitation.message} »</p>}
            <div className="invitation__sees">
                <h2>En acceptant, ton coach pourra voir</h2>
                <ul>
                    {['Ton profil et ton objectif', 'Tes séances, ton poids et tes bilans', 'Tes photos de suivi, si tu en ajoutes'].map(t => (
                        <li key={t}><Check size={18} aria-hidden /> {t}</li>
                    ))}
                </ul>
            </div>
            <div className="invitation__actions">
                {confirmDecline ? (
                    <>
                        <p style={{ textAlign: 'center' }}>Refuser l’invitation de {coachName} ? Le lien ne marchera plus.</p>
                        <Button variant="danger" size="lg" fullWidth isLoading={busy} onClick={decline}>Oui, refuser</Button>
                        <Button variant="secondary" size="lg" fullWidth disabled={busy} onClick={() => setConfirmDecline(false)}>Revenir</Button>
                    </>
                ) : (
                    <>
                        <Button size="lg" fullWidth isLoading={busy} onClick={start}>Accepter l’invitation</Button>
                        <Button variant="secondary" size="lg" fullWidth disabled={busy} onClick={() => setConfirmDecline(true)}>Refuser</Button>
                    </>
                )}
            </div>
            <p className="invitation__muted" style={{ textAlign: 'center' }}>
                Invitation valable jusqu’au {day(invitation.expiresAt)}.
            </p>
        </>);
};

export default InvitationPage;
