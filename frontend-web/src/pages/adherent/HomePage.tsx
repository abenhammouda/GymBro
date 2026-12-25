import React from 'react';
import { Link } from 'react-router-dom';
import { Check } from 'lucide-react';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading, NoCoach, Nutrition } from '../../components/adherent/Parts';
import { isOn, longDay, monday, sumMacros, useWeek } from '../../components/adherent/week';
import { useAuth } from '../../contexts/AuthContext';

const HomePage: React.FC = () => {
    const { user } = useAuth();
    const today = new Date();
    const { week, failed, retry } = useWeek(monday(today));

    const content = () => {
        if (failed) return <LoadError onRetry={retry} />;
        if (!week) return <Loading />;
        if (!week.coach) return <NoCoach />;

        const sessions = week.sessions.filter(s => isOn(s.date, today));
        const todo = sessions.find(s => !s.done);
        const next = week.sessions.find(s => !s.done && new Date(s.date) > today);
        const meals = week.meals.filter(m => isOn(m.date, today));
        const doneThisWeek = week.sessions.filter(s => s.done).length;

        return (
            <>
                {week.coach.paused && <p className="adh-note">{week.coach.name} a mis ton suivi en pause. Ton programme reste consultable.</p>}
                <section className="adh-hero">
                    <div>
                        <span>Ta séance du jour</span>
                        <h2>{todo?.name ?? (sessions.length ? 'Séance faite, bravo !' : 'Repos aujourd’hui')}</h2>
                        <p>
                            {todo
                                ? [`${todo.exerciseCount} exercice${todo.exerciseCount > 1 ? 's' : ''}`, todo.estimatedMinutes && `${todo.estimatedMinutes} min`, todo.time].filter(Boolean).join(' · ')
                                : next ? `Prochaine séance : ${next.name}, ${longDay(new Date(next.date)).toLowerCase()}.` : 'Rien d’autre de prévu cette semaine.'}
                        </p>
                    </div>
                    {todo
                        ? <Link className="adh-hero__button" to={`/espace/seance/${todo.id}`} state={{ start: true }}>Commencer la séance</Link>
                        : <Link className="adh-hero__button" to="/espace/programme">Voir mon programme</Link>}
                </section>
                <div className="adh-columns">
                    <section className="adh-card">
                        <div className="adh-card__head">
                            <h2>Nutrition d’aujourd’hui</h2>
                            <Link className="adh-link" to="/espace/repas">Voir mes repas</Link>
                        </div>
                        <Nutrition eaten={sumMacros(meals.filter(m => m.eaten))} target={week.dailyTarget} />
                        <p className="adh-muted">
                            {meals.length ? `${meals.filter(m => m.eaten).length} repas sur ${meals.length} mangés` : 'Aucun repas prévu aujourd’hui.'}
                        </p>
                    </section>
                    <section className="adh-card">
                        <div className="adh-card__head">
                            <h2>Ta semaine</h2>
                            <Link className="adh-link" to="/espace/programme">Tout voir</Link>
                        </div>
                        {week.sessions.length === 0 ? <p className="adh-muted">Aucune séance prévue cette semaine.</p> : (
                            <>
                                <p className="adh-muted">{doneThisWeek} séance{doneThisWeek > 1 ? 's' : ''} sur {week.sessions.length} faite{doneThisWeek > 1 ? 's' : ''}</p>
                                <ul className="adh-list">
                                    {week.sessions.map(s => (
                                        <li key={s.id}>
                                            <Link to={`/espace/seance/${s.id}`}>
                                                <span><strong>{s.name}</strong><small>{longDay(new Date(s.date))}</small></span>
                                                {s.done && <span className="adh-tag adh-tag--done"><Check size={14} aria-hidden /> Faite</span>}
                                            </Link>
                                        </li>
                                    ))}
                                </ul>
                            </>
                        )}
                    </section>
                </div>
            </>
        );
    };

    return <AdherentLayout title={`Bonjour ${user?.name?.split(' ')[0] ?? ''}`} subtitle={longDay(today)}>{content()}</AdherentLayout>;
};

export default HomePage;
