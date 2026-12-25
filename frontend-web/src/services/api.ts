import axios from 'axios';
import { API_URL, renewSessionOn401 } from './session';

// Create axios instance with base configuration
const api = axios.create({
    baseURL: `${API_URL}/api`,
    timeout: 10000,
    withCredentials: true, // Required for CORS with credentials
    headers: {
        'Content-Type': 'application/json',
    },
});


// Request interceptor - Add JWT token to requests
api.interceptors.request.use(
    (config) => {
        const token = localStorage.getItem('authToken');
        if (token && config.headers) {
            config.headers.Authorization = `Bearer ${token}`;
        }
        return config;
    },
    (error) => {
        return Promise.reject(error);
    }
);

// Session expirée : renouvelée automatiquement. Certaines pages appellent axios directement, d'où les deux.
renewSessionOn401(api);
renewSessionOn401(axios);

export default api;

// Helper function to handle API errors
export const handleApiError = (error: unknown): string => {
    if (axios.isAxiosError(error)) {
        if (error.response) {
            // Server responded with error
            return error.response.data?.message || error.response.data?.errors?.[0] || 'An error occurred';
        } else if (error.request) {
            // Request made but no response
            return 'No response from server. Please check your connection.';
        }
    }
    return 'An unexpected error occurred';
};
