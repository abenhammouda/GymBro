import { useCallback, useEffect, useState } from 'react';
import { addDays, format, startOfWeek } from 'date-fns';
import { fr } from 'date-fns/locale';
import { mySpaceService } from '../../services/mySpace.service';
import type { Effort, Macros, MyMeal, MyWeek } from '../../services/mySpace.service';

export const EFFORT: Record<Effort, string> = { Easy: 'Facile', Ok: 'Correct', Hard: 'Difficile' };

/** Clé d'un jour, dans le fuseau de l'adhérent. */
export const dayKey = (date: Date) => format(date, 'yyyy-MM-dd');
export const isOn = (iso: string, date: Date) => iso.slice(0, 10) === dayKey(date);
export const monday = (date: Date) => startOfWeek(date, { weekStartsOn: 1 });
export const weekDays = (start: Date) => Array.from({ length: 7 }, (_, i) => addDays(start, i));
export const longDay = (date: Date) => {
    const text = format(date, 'EEEE d MMMM', { locale: fr });
    return text[0].toUpperCase() + text.slice(1);
};

export const sumMacros = (meals: MyMeal[]): Macros => meals.reduce((t, m) => ({
    calories: t.calories + (m.macros?.calories ?? 0),
    proteins: t.proteins + (m.macros?.proteins ?? 0),
    carbs: t.carbs + (m.macros?.carbs ?? 0),
    fats: t.fats + (m.macros?.fats ?? 0),
}), { calories: 0, proteins: 0, carbs: 0, fats: 0 });

/** Semaine affichée. `week` reste vide pendant le chargement d'une autre semaine. */
export const useWeek = (start: Date) => {
    const key = dayKey(start);
    const [loaded, setLoaded] = useState<{ key: string; week?: MyWeek } | null>(null);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let ignore = false;
        mySpaceService.getWeek(key)
            .then(week => { if (!ignore) setLoaded({ key, week }); })
            .catch(() => { if (!ignore) setLoaded({ key }); });
        return () => { ignore = true; };
    }, [key, attempt]);

    const updateMeal = useCallback((id: number, eaten: boolean) => setLoaded(l => l?.week
        ? { ...l, week: { ...l.week, meals: l.week.meals.map(m => (m.id === id ? { ...m, eaten } : m)) } } : l), []);

    const current = loaded?.key === key ? loaded : null;
    return {
        week: current?.week,
        failed: !!current && !current.week,
        retry: () => { setLoaded(null); setAttempt(a => a + 1); },
        updateMeal,
    };
};
