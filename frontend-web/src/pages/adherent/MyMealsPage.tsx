import React, { useState } from 'react';
import { addDays } from 'date-fns';
import toast from 'react-hot-toast';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading, NoCoach, Nutrition, Stepper } from '../../components/adherent/Parts';
import { dayKey, isOn, longDay, monday, sumMacros, useWeek } from '../../components/adherent/week';
import { mySpaceService } from '../../services/mySpace.service';
import type { MyMeal } from '../../services/mySpace.service';

const MyMealsPage: React.FC = () => {
    const today = new Date();
    const [day, setDay] = useState(today);
    const { week, failed, retry, updateMeal } = useWeek(monday(day));
    const isToday = dayKey(day) === dayKey(today);
    const isFuture = dayKey(day) > dayKey(today);

    const toggle = async (meal: MyMeal) => {
        updateMeal(meal.id, !meal.eaten);
        try {
            await mySpaceService.setMealEaten(meal.id, !meal.eaten);
        } catch {
            updateMeal(meal.id, meal.eaten);
            toast.error('Ce repas n’a pas pu être enregistré. Réessaie.');
        }
    };

    const content = () => {
        if (failed) return <LoadError onRetry={retry} />;
        if (!week) return <Loading />;
        const meals = week.meals.filter(m => isOn(m.date, day));
        if (!week.coach && meals.length === 0) return <NoCoach />;
        const eaten = meals.filter(m => m.eaten);

        return (
            <div className="adh-columns adh-columns--meals">
                <section className="adh-meals">
                    {meals.length === 0
                        ? <div className="adh-card"><p className="adh-muted">Aucun repas prévu ce jour-là.</p></div>
                        : <p className="adh-muted">{isFuture ? 'Tu pourras cocher ces repas le jour venu.' : `${eaten.length} sur ${meals.length} mangés`}</p>}
                    {meals.map(m => (
                        <label key={m.id} className={`adh-card adh-meal ${m.eaten ? 'adh-meal--eaten' : ''}`}>
                            <input type="checkbox" checked={m.eaten} disabled={isFuture || !week.coach} onChange={() => toggle(m)} />
                            <span className="adh-meal__body">
                                <span className="adh-card__head"><strong>{m.name}</strong>{m.time && <span className="adh-muted">{m.time}</span>}</span>
                                {m.coachNote && <span>« {m.coachNote} »</span>}
                                {m.description && <span className="adh-muted">{m.description}</span>}
                                {m.ingredients.length > 0 && <span>{m.ingredients.map(i => `${i.name} ${Math.round(i.grams)} g`).join(', ')}</span>}
                                {m.freeMeal ? <span className="adh-muted">Mange ce que tu veux, ton coach l’a prévu.</span>
                                    : <span className="adh-muted">{m.macros
                                        ? `${Math.round(m.macros.calories)} kcal · P ${Math.round(m.macros.proteins)} g · G ${Math.round(m.macros.carbs)} g · L ${Math.round(m.macros.fats)} g`
                                        : 'Calories pas encore calculées'}</span>}
                            </span>
                        </label>
                    ))}
                </section>
                <section className="adh-card">
                    <h2>Déjà mangé</h2>
                    <Nutrition eaten={sumMacros(eaten)} target={week.dailyTarget} />
                    {eaten.some(m => !m.macros) && <p className="adh-muted">Les repas sans calories connues ne sont pas comptés.</p>}
                </section>
            </div>
        );
    };

    return (
        <AdherentLayout title="Mes repas" subtitle="Coche ce que tu as mangé">
            <Stepper label={isToday ? `Aujourd’hui, ${longDay(day).toLowerCase()}` : longDay(day)} previous="Jour précédent" next="Jour suivant"
                onPrevious={() => setDay(d => addDays(d, -1))} onNext={() => setDay(d => addDays(d, 1))}
                onToday={isToday ? undefined : () => setDay(new Date())} />
            {content()}
        </AdherentLayout>
    );
};

export default MyMealsPage;
