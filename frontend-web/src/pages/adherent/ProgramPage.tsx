import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { addWeeks, differenceInCalendarWeeks, format } from 'date-fns';
import { fr } from 'date-fns/locale';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading, NoCoach, Stepper } from '../../components/adherent/Parts';
import { dayKey, EFFORT, isOn, longDay, monday, useWeek, weekDays } from '../../components/adherent/week';

const ProgramPage: React.FC = () => {
    const today = new Date();
    const thisMonday = monday(today);
    const [start, setStart] = useState(thisMonday);
    const { week, failed, retry } = useWeek(start);
    const days = weekDays(start);
    const isThisWeek = dayKey(start) === dayKey(thisMonday);

    const weekOf = (iso: string) => differenceInCalendarWeeks(new Date(iso), new Date(week!.coach!.startDate), { weekStartsOn: 1 }) + 1;
    const number = week?.coach ? weekOf(dayKey(start) + 'T00:00:00') : 0;
    const total = week?.coach?.endDate ? weekOf(week.coach.endDate) : 0;
    const inProgram = number >= 1 && (!total || number <= total);

    const content = () => {
        if (failed) return <LoadError onRetry={retry} />;
        if (!week) return <Loading />;
        return (
            <>
                {!week.coach && isThisWeek && <NoCoach />}
                {week.coach && inProgram && (
                    <section className="adh-card">
                        <strong>Semaine {number}{total ? ` sur ${total}` : ` avec ${week.coach.name}`}</strong>
                        {!!total && <div className="adh-bar__track" aria-hidden><i className="adh-bar__fill--p" style={{ width: `${(number / total) * 100}%` }} /></div>}
                    </section>
                )}
                <ol className="adh-days">
                    {days.map(day => {
                        const sessions = week.sessions.filter(s => isOn(s.date, day));
                        const isToday = dayKey(day) === dayKey(today);
                        return (
                            <li key={dayKey(day)} className={`adh-card adh-day ${isToday ? 'adh-day--today' : ''}`}>
                                <div className="adh-card__head">
                                    <strong>{longDay(day)}</strong>
                                    {isToday && <span className="adh-tag">Aujourd’hui</span>}
                                </div>
                                {sessions.length === 0 ? <p className="adh-muted">Repos</p> : (
                                    <ul className="adh-list">
                                        {sessions.map(s => (
                                            <li key={s.id}>
                                                <Link to={`/espace/seance/${s.id}`}>
                                                    <span>
                                                        <strong>{s.name}</strong>
                                                        <small>
                                                            {(s.done
                                                                ? [s.durationMinutes != null && `${s.durationMinutes} min`, s.effort && EFFORT[s.effort]]
                                                                : [s.time, `${s.exerciseCount} exercice${s.exerciseCount > 1 ? 's' : ''}`, s.estimatedMinutes && `${s.estimatedMinutes} min`]
                                                            ).filter(Boolean).join(' · ')}
                                                        </small>
                                                    </span>
                                                    {s.done ? <span className="adh-tag adh-tag--done">Faite</span>
                                                        : dayKey(day) < dayKey(today) && <span className="adh-tag adh-tag--missed">Pas faite</span>}
                                                </Link>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </li>
                        );
                    })}
                </ol>
            </>
        );
    };

    return (
        <AdherentLayout title="Mon programme" subtitle={week?.coach ? `Préparé par ${week.coach.name}` : undefined}>
            <Stepper label={`${format(days[0], 'd MMM', { locale: fr })} – ${format(days[6], 'd MMM yyyy', { locale: fr })}`}
                previous="Semaine précédente" next="Semaine suivante"
                onPrevious={() => setStart(s => addWeeks(s, -1))} onNext={() => setStart(s => addWeeks(s, 1))}
                onToday={isThisWeek ? undefined : () => setStart(thisMonday)} />
            {content()}
        </AdherentLayout>
    );
};

export default ProgramPage;
