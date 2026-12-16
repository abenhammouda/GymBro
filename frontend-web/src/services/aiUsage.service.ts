import api from './api';

export interface AiUsage {
    used: number;
    limit: number;
    remaining: number;
    periodStart: string;
    periodEnd: string;
}

export const aiUsageService = {
    /** Quota IA du coach connecté pour le mois civil (UTC) en cours. */
    getMyUsage: async (): Promise<AiUsage> => {
        const response = await api.get<AiUsage>('/ai-usage/me');
        return response.data;
    },
};
