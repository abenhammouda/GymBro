import api from './api';
import type { Meal, CreateMealRequest, UpdateMealRequest, ManualMacros } from '../types';

export const mealService = {
    getMealsByTab: async (tabId: number): Promise<Meal[]> => {
        const response = await api.get(`/meals?tabId=${tabId}`);
        return response.data;
    },

    createMeal: async (data: CreateMealRequest, imageFile?: File): Promise<Meal> => {
        const formData = new FormData();
        formData.append('mealData', JSON.stringify(data));
        if (imageFile) formData.append('imageFile', imageFile);

        const response = await api.post('/meals', formData, {
            headers: { 'Content-Type': 'multipart/form-data' }
        });
        return response.data;
    },

    updateMeal: async (mealId: number, data: UpdateMealRequest, imageFile?: File): Promise<Meal> => {
        const formData = new FormData();
        formData.append('mealData', JSON.stringify(data));
        if (imageFile) formData.append('imageFile', imageFile);

        const response = await api.put(`/meals/${mealId}`, formData, {
            headers: { 'Content-Type': 'multipart/form-data' }
        });
        return response.data;
    },

    deleteMeal: async (mealId: number): Promise<void> => {
        await api.delete(`/meals/${mealId}`);
    },

    /**
     * Vérification gratuite (cache + base CIQUAL, aucun appel IA) : renvoie les aliments inconnus.
     * Liste vide → le calcul des macros ne consommera pas de quota IA.
     */
    checkIngredients: async (names: string[]): Promise<string[]> => {
        const response = await api.post('/meals/check-ingredients', { names });
        return response.data.unknown ?? [];
    },

    calculateMacros: async (mealId: number): Promise<Meal> => {
        const response = await api.post(`/meals/${mealId}/calculate-macros`);
        return response.data;
    },

    setIngredientMacros: async (
        mealId: number,
        ingredientId: number,
        macros: ManualMacros
    ): Promise<Meal> => {
        const response = await api.put(
            `/meals/${mealId}/ingredients/${ingredientId}/macros`,
            macros
        );
        return response.data;
    }
};
