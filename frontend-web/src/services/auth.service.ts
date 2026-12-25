import axios from 'axios';
import api, { handleApiError } from './api';
import type {
    LoginRequest,
    RegisterCoachRequest,
    RegisterAdherentRequest,
    VerifyCodeRequest,
    SendVerificationCodeRequest,
    AuthResponse,
    RefreshTokenRequest
} from '../types';


/** Refus d'un parcours d'auth avec un code stable renvoyé par l'API (« no_account », « account_exists »…). */
export class AuthFlowError extends Error {
    code?: string;
    constructor(message: string, code?: string) {
        super(message);
        this.code = code;
    }
}

const toFlowError = (error: unknown): AuthFlowError => {
    const code = axios.isAxiosError(error) ? error.response?.data?.code : undefined;
    return new AuthFlowError(handleApiError(error), code);
};

export interface GoogleRegisterCoachData {
    idToken: string;
    name: string;
    phoneNumber?: string;
    specialization?: string;
    bio?: string;
}

class AuthService {
    private storeSession(data: AuthResponse) {
        if (!data.accessToken) return;
        localStorage.setItem('accessToken', data.accessToken);
        localStorage.setItem('authToken', data.accessToken);
        localStorage.setItem('refreshToken', data.refreshToken);
        localStorage.setItem('user', JSON.stringify(data.user));
        localStorage.setItem('userType', data.userType);
    }

    /** Connexion Google d'un coach existant (code « no_account » s'il n'a pas de compte). */
    async googleLogin(idToken: string): Promise<AuthResponse> {
        try {
            const response = await api.post<AuthResponse>('/auth/google/login', { idToken });
            this.storeSession(response.data);
            return response.data;
        } catch (error) {
            throw toFlowError(error);
        }
    }

    /** Inscription Google d'un coach : le compte est créé et connecté directement. */
    async googleRegisterCoach(data: GoogleRegisterCoachData): Promise<AuthResponse> {
        try {
            const response = await api.post<AuthResponse>('/auth/google/register/coach', data);
            this.storeSession(response.data);
            return response.data;
        } catch (error) {
            throw toFlowError(error);
        }
    }

    /** Demande un code de réinitialisation (la réponse est la même que le compte existe ou non). */
    async forgotPassword(email: string): Promise<void> {
        try {
            await api.post('/auth/forgot-password', { email });
        } catch (error) {
            throw toFlowError(error);
        }
    }

    async resetPassword(email: string, code: string, newPassword: string): Promise<string> {
        try {
            const response = await api.post<{ message: string }>('/auth/reset-password', { email, code, newPassword });
            return response.data.message;
        } catch (error) {
            throw toFlowError(error);
        }
    }

    /**
     * Login with email/phone and password
     */
    async login(credentials: LoginRequest): Promise<AuthResponse> {
        try {
            const response = await api.post<AuthResponse>('/auth/login', credentials);

            // Store tokens and user info
            if (response.data.accessToken) {
                localStorage.setItem('accessToken', response.data.accessToken);
                localStorage.setItem('authToken', response.data.accessToken); // For backward compatibility
                localStorage.setItem('refreshToken', response.data.refreshToken);
                localStorage.setItem('user', JSON.stringify(response.data.user));
                localStorage.setItem('userType', response.data.userType);
            }

            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Register new coach
     */
    async registerCoach(data: RegisterCoachRequest): Promise<{ message: string }> {
        try {
            const response = await api.post('/auth/register/coach', data);
            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Register new adherent
     */
    async registerAdherent(data: RegisterAdherentRequest): Promise<{ message: string }> {
        try {
            const response = await api.post('/auth/register/adherent', data);
            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Send verification code
     */
    async sendVerificationCode(data: SendVerificationCodeRequest): Promise<{ message: string }> {
        try {
            const response = await api.post('/auth/send-verification-code', data);
            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Verify email/phone with code
     */
    async verifyCode(data: VerifyCodeRequest): Promise<AuthResponse> {
        try {
            const response = await api.post<AuthResponse>('/auth/verify', data);

            // Store tokens and user info
            if (response.data.accessToken) {
                localStorage.setItem('authToken', response.data.accessToken);
                localStorage.setItem('refreshToken', response.data.refreshToken);
                localStorage.setItem('user', JSON.stringify(response.data.user));
                localStorage.setItem('userType', response.data.userType);
            }

            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Refresh access token
     */
    async refreshToken(refreshToken: string): Promise<AuthResponse> {
        try {
            const response = await api.post<AuthResponse>('/auth/refresh-token', { refreshToken });

            // Update tokens
            if (response.data.accessToken) {
                localStorage.setItem('authToken', response.data.accessToken);
                localStorage.setItem('refreshToken', response.data.refreshToken);
            }

            return response.data;
        } catch (error) {
            throw new Error(handleApiError(error));
        }
    }

    /**
     * Logout user
     */
    logout(): void {
        localStorage.removeItem('authToken');
        localStorage.removeItem('accessToken');
        localStorage.removeItem('refreshToken');
        localStorage.removeItem('user');
        localStorage.removeItem('userType');
    }

    /**
     * Get current user from localStorage
     */
    getCurrentUser() {
        const userStr = localStorage.getItem('user');
        return userStr ? JSON.parse(userStr) : null;
    }

    /**
     * Check if user is authenticated
     */
    isAuthenticated(): boolean {
        return !!localStorage.getItem('authToken');
    }

    /**
     * Get auth token
     */
    getToken(): string | null {
        return localStorage.getItem('authToken');
    }
}

export default new AuthService();
