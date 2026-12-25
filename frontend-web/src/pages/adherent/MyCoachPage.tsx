import React, { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { format } from 'date-fns';
import { fr } from 'date-fns/locale';
import { Check, MessageCircle } from 'lucide-react';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading, NoCoach } from '../../components/adherent/Parts';
import Avatar from '../../components/ui/Avatar';
import { mySpaceService } from '../../services/mySpace.service';
import type { MyCoach } from '../../services/mySpace.service';

const day = (iso: string) => format(new Date(iso.slice(0, 10) + 'T00:00:00'), 'd MMMM yyyy', { locale: fr });
const and = (items: string[]) => items.join(', ').replace(/, ([^,]*)$/, ' et $1');

const MyCoachPage: React.FC = () => {
    const [state, setState] = useState<{ coach?: MyCoach } | 'loading' | 'failed'>('loading');

    const load = useCallback(() => {
        mySpaceService.getCoach().then(coach => setState({ coach })).catch(() => setState('failed'));
    }, []);
    useEffect(load, [load]);

    const content = () => {
        if (state === 'loading') return <Loading />;
        if (state === 'failed') return <LoadError onRetry={() => { setState('loading'); load(); }} />;
        const { coach } = state;
        if (!coach) return <NoCoach />;
        const past = coach.sharedPast;
        const shared = past ? [past.measures && 'ton poids et tes mesures', past.sessions && 'tes séances faites', past.photos && 'tes photos'].filter(x => x !== false) : [];

        return (
            <div className="adh-columns">
                <section className="adh-card">
                    <div className="adh-coach">
                        <Avatar name={coach.name} src={coach.picture} alt="" size="xl" />
                        <div>
                            <h2>{coach.name}</h2>
                            {coach.specialization && <p className="adh-muted">{coach.specialization}</p>}
                        </div>
                    </div>
                    {coach.bio && <p>{coach.bio}</p>}
                    <p className="adh-muted">
                        Suivi commencé le {day(coach.startDate)}.
                        {coach.endDate && !coach.paused && ` Fin prévue le ${day(coach.endDate)}.`}
                    </p>
                    {coach.paused && <p className="adh-note">Ton suivi est en pause. Tu peux quand même écrire à {coach.name}.</p>}
                    <Link className="adh-button" to="/espace/messages"><MessageCircle size={18} aria-hidden /> Écrire à {coach.name}</Link>
                </section>
                <section className="adh-card">
                    <h2>Ce que ton coach peut voir</h2>
                    <ul className="adh-checks">
                        {['Ton profil et ton objectif', 'Tes séances et tes repas cochés', 'Ton poids, tes mesures et tes photos de suivi'].map(item => (
                            <li key={item}><Check size={18} aria-hidden /> {item}</li>
                        ))}
                    </ul>
                    {past && (
                        <p>
                            {shared.length > 0
                                ? `De tes suivis précédents, tu as partagé ${and(shared)}.`
                                : 'Tu n’as rien partagé de tes suivis précédents.'} Tes anciens messages restent privés.
                        </p>
                    )}
                    <p className="adh-muted">Aucun autre adhérent ne voit ton profil.</p>
                </section>
            </div>
        );
    };

    return <AdherentLayout title="Mon coach">{content()}</AdherentLayout>;
};

export default MyCoachPage;
