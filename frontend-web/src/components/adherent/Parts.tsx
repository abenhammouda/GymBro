import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import Button from '../ui/Button';
import Input from '../ui/Input';
import type { Macros } from '../../services/mySpace.service';

export const Loading: React.FC = () => <p className="adh-muted" role="status">Chargement…</p>;

export const LoadError: React.FC<{ onRetry: () => void }> = ({ onRetry }) => (
    <section className="adh-card adh-empty" role="alert">
        <h2>Impossible de charger cette page</h2>
        <p className="adh-muted">Vérifie ta connexion, puis réessaie.</p>
        <Button onClick={onRetry}>Réessayer</Button>
    </section>
);

/** Pas de suivi en cours : l'adhérent colle le lien reçu de son coach. */
export const NoCoach: React.FC = () => {
    const navigate = useNavigate();
    const [link, setLink] = useState('');
    const [error, setError] = useState('');

    const open = (e: React.FormEvent) => {
        e.preventDefault();
        const token = link.trim().match(/\/invitation\/([\w-]+)/)?.[1];
        if (token) navigate(`/invitation/${token}`);
        else setError('Ce lien n’est pas une invitation CoachFlow.');
    };

    return (
        <section className="adh-card adh-empty">
            <h2>Tu n’as pas de coach pour le moment</h2>
            <p className="adh-muted">Un coach t’a envoyé une invitation ? Ouvre son lien, ou colle-le ici.</p>
            <form onSubmit={open}>
                <Input id="invitation-link" label="Lien d’invitation" value={link} error={error} fullWidth required
                    onChange={e => { setLink(e.target.value); setError(''); }} />
                <Button type="submit" size="lg" fullWidth>Voir l’invitation</Button>
            </form>
            <p className="adh-muted">Les séances que tu as déjà faites restent dans « Mon programme ».</p>
        </section>
    );
};

interface StepperProps { label: string; previous: string; next: string; onPrevious: () => void; onNext: () => void; onToday?: () => void }

/** Navigation d'un jour ou d'une semaine à l'autre. */
export const Stepper: React.FC<StepperProps> = ({ label, previous, next, onPrevious, onNext, onToday }) => (
    <div className="adh-stepper">
        <button type="button" className="adh__icon" aria-label={previous} onClick={onPrevious}><ChevronLeft size={20} /></button>
        <strong aria-live="polite">{label}</strong>
        <button type="button" className="adh__icon" aria-label={next} onClick={onNext}><ChevronRight size={20} /></button>
        {onToday && <button type="button" className="adh-link" onClick={onToday}>Aujourd’hui</button>}
    </div>
);

const Bar: React.FC<{ label: string; value: number; target?: number; kind: string }> = ({ label, value, target, kind }) => (
    <div className="adh-bar">
        <div><span>{label}</span><span><strong>{Math.round(value)}</strong>{target ? ` / ${Math.round(target)}` : ''} g</span></div>
        {!!target && <div className="adh-bar__track" aria-hidden><i className={`adh-bar__fill--${kind}`} style={{ width: `${Math.min(100, (value / target) * 100)}%` }} /></div>}
    </div>
);

/** Déjà mangé, comparé à l'objectif du coach (sans objectif : seulement les valeurs). */
export const Nutrition: React.FC<{ eaten: Macros; target?: Macros }> = ({ eaten, target }) => {
    const share = target?.calories ? Math.min(1, eaten.calories / target.calories) : 0;
    const around = 2 * Math.PI * 52;
    return (
        <div className="adh-nutrition">
            <div className="adh-donut">
                <svg viewBox="0 0 120 120" aria-hidden>
                    <circle cx="60" cy="60" r="52" className="adh-donut__track" />
                    {share > 0 && <circle cx="60" cy="60" r="52" className="adh-donut__value" strokeDasharray={`${share * around} ${around}`} />}
                </svg>
                <div><strong>{Math.round(eaten.calories)}</strong><span>{target ? `sur ${Math.round(target.calories)} kcal` : 'kcal'}</span></div>
            </div>
            <div className="adh-bars">
                <Bar label="Protéines" value={eaten.proteins} target={target?.proteins} kind="p" />
                <Bar label="Glucides" value={eaten.carbs} target={target?.carbs} kind="c" />
                <Bar label="Lipides" value={eaten.fats} target={target?.fats} kind="f" />
            </div>
        </div>
    );
};
