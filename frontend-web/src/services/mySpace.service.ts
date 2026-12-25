import api from './api';
import type { Message } from '../types';

/** Espace de l'adhérent connecté (B-012). Les dates sont des jours, sans fuseau : « 2026-12-25T00:00:00 ». */
export interface Macros { calories: number; proteins: number; carbs: number; fats: number }
export interface MyCoach {
    name: string;
    specialization?: string;
    bio?: string;
    picture?: string;
    paused: boolean;
    startDate: string;
    endDate?: string;
    /** Ce que l'adhérent a partagé de ses suivis précédents ; absent s'il n'en avait pas. */
    sharedPast?: { measures: boolean; sessions: boolean; photos: boolean };
}
export interface MyConversation { coach?: MyCoach; messages: Message[]; hasOlder: boolean }
export type Effort = 'Easy' | 'Ok' | 'Hard';

export interface MySession {
    id: number;
    date: string;
    time?: string;
    name: string;
    estimatedMinutes?: number;
    exerciseCount: number;
    done: boolean;
    durationMinutes?: number;
    effort?: Effort;
}

export interface MyExercise {
    exerciseTemplateId: number;
    name: string;
    sets: number;
    reps: number;
    restSeconds: number;
    notes?: string;
    instructions?: string;
    videoUrl?: string;
    lastWeightKg?: number;
}

export interface SetLog { exerciseTemplateId: number; exerciseName: string; setNumber: number; weightKg?: number; reps?: number }

export interface MySessionDetail extends MySession {
    description?: string;
    note?: string;
    canEdit: boolean;
    exercises: MyExercise[];
    sets: SetLog[];
}

export interface MyMeal {
    id: number;
    date: string;
    time?: string;
    name: string;
    description?: string;
    eaten: boolean;
    freeMeal: boolean;
    coachNote?: string;
    ingredients: { name: string; grams: number }[];
    macros?: Macros;
}

export interface MyWeek { start: string; coach?: MyCoach; dailyTarget?: Macros; sessions: MySession[]; meals: MyMeal[] }

export const mySpaceService = {
    getWeek: async (start: string) => (await api.get<MyWeek>('/my/week', { params: { start } })).data,
    getSession: async (id: number) => (await api.get<MySessionDetail>(`/my/sessions/${id}`)).data,
    finishSession: async (id: number, durationMinutes: number, sets: Omit<SetLog, 'exerciseName'>[]) => {
        await api.post(`/my/sessions/${id}/finish`, { durationMinutes, sets });
    },
    sendFeedback: async (id: number, effort: Effort | undefined, note: string) => {
        await api.put(`/my/sessions/${id}/feedback`, { effort, note });
    },
    /** Vide sans suivi en cours. */
    getCoach: async () => (await api.get<MyCoach | ''>('/my/coach')).data || undefined,
    getMessages: async (before?: number) => (await api.get<MyConversation>('/my/messages', { params: { before } })).data,
    sendMessage: async (text: string) => (await api.post<Message>('/my/messages', { text })).data,
    markMessagesRead: async () => { await api.put('/my/messages/read'); },
    getUnreadCount: async () => (await api.get<{ count: number }>('/my/messages/unread-count')).data.count,
    setMealEaten: async (id: number, eaten: boolean) => {
        await api.put(`/my/meals/${id}/eaten`, { eaten });
    },
};
