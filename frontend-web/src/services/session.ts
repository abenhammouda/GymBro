import axios, { type AxiosInstance, type InternalAxiosRequestConfig } from 'axios';

export const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5085';

// Le jeton d'accès dure 1 heure, celui de renouvellement 7 jours.
const SESSION_KEYS = ['authToken', 'accessToken', 'refreshToken', 'user', 'userType'];

/** Page d'accueil selon le compte connecté : chaque rôle a son espace. */
export const homePath = () => (localStorage.getItem('userType') === 'Adherent' ? '/espace' : '/dashboard');

export const clearSession = () => SESSION_KEYS.forEach((key) => localStorage.removeItem(key));

const expireSession = () => {
    clearSession();
    // Page d'invitation : y rester, elle propose elle-même de se connecter.
    const { pathname } = window.location;
    if (pathname !== '/login' && !pathname.startsWith('/invitation/')) window.location.href = '/login';
};

// Un seul renouvellement à la fois, même si plusieurs requêtes échouent ensemble.
let pending: Promise<string> | null = null;

const refreshSession = (): Promise<string> => {
    pending ??= (async () => {
        const { data } = await axios.create().post(`${API_URL}/api/auth/refresh-token`, {
            refreshToken: localStorage.getItem('refreshToken') ?? '',
        });
        localStorage.setItem('authToken', data.accessToken);
        localStorage.setItem('accessToken', data.accessToken);
        localStorage.setItem('refreshToken', data.refreshToken);
        return data.accessToken as string;
    })()
        .catch((error) => {
            // Refus de l'API : la session est finie. Panne réseau : on garde la session, la requête échoue seule.
            if (axios.isAxiosError(error) && error.response?.status === 401) expireSession();
            throw error;
        })
        .finally(() => {
            pending = null;
        });
    return pending;
};

const isExpired = (token: string): boolean => {
    try {
        const payload = JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
        return payload.exp * 1000 < Date.now() + 30_000;
    } catch {
        return true;
    }
};

/** Jeton utilisable tout de suite, renouvelé s'il est expiré (connexion et reconnexion du chat). */
export const getFreshToken = async (): Promise<string> => {
    const token = localStorage.getItem('authToken');
    return token && !isExpired(token) ? token : refreshSession();
};

type RetriableConfig = InternalAxiosRequestConfig & { _retry?: boolean };

/** Sur un 401 : renouvelle la session puis rejoue la requête une fois. */
export const renewSessionOn401 = (instance: AxiosInstance) => {
    instance.interceptors.response.use(undefined, async (error) => {
        const request = error.config as RetriableConfig | undefined;
        // /auth/ : un 401 y veut dire « mauvais mot de passe », pas « session expirée ».
        if (error.response?.status !== 401 || !request || request._retry || request.url?.includes('/auth/')) {
            return Promise.reject(error);
        }

        request._retry = true;
        const current = localStorage.getItem('authToken');
        // Déjà renouvelé entre-temps (autre requête, autre onglet) : le nouveau jeton suffit.
        const alreadyRenewed = current && request.headers.Authorization !== `Bearer ${current}`;
        let token: string;
        try {
            token = alreadyRenewed ? current : await refreshSession();
        } catch {
            return Promise.reject(error);
        }
        request.headers.Authorization = `Bearer ${token}`;
        return instance(request);
    });
};
