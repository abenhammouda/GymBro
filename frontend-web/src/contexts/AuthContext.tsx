import React, { createContext, useContext, useState, useEffect, type ReactNode } from 'react';
import type { User } from '../types';
import authService from '../services/auth.service';
import signalRService from '../services/signalr.service';
import { readGoogleProfile } from '../components/auth/GoogleButton';

interface AuthContextType {
    user: User | null;
    isAuthenticated: boolean;
    isLoading: boolean;
    login: (emailOrPhone: string, password: string, userType?: 'Coach' | 'Adherent') => Promise<void>;
    loginWithGoogle: (idToken: string, userType: 'Coach' | 'Adherent') => Promise<void>;
    registerWithGoogle: (idToken: string, userType: 'Coach' | 'Adherent') => Promise<void>;
    logout: () => void;
    setUser: (user: User | null) => void;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

interface AuthProviderProps {
    children: ReactNode;
}

export const AuthProvider: React.FC<AuthProviderProps> = ({ children }) => {
    const [user, setUser] = useState<User | null>(null);
    const [isLoading, setIsLoading] = useState(true);

    // Check for existing auth on mount
    useEffect(() => {
        const initAuth = () => {
            try {
                const currentUser = authService.getCurrentUser();
                if (currentUser && authService.isAuthenticated()) {
                    setUser(currentUser);
                }
            } catch (error) {
                console.error('Failed to initialize auth:', error);
            } finally {
                setIsLoading(false);
            }
        };

        initAuth();
    }, []);

    const login = async (emailOrPhone: string, password: string, userType: 'Coach' | 'Adherent' = 'Coach') => {
        try {
            const response = await authService.login({ emailOrPhone, password, userType });
            setUser(response.user);
        } catch (error) {
            throw error;
        }
    };

    const loginWithGoogle = async (idToken: string, userType: 'Coach' | 'Adherent') => {
        const response = await authService.googleLogin(idToken, userType);
        setUser(response.user);
    };

    // Inscription en un clic : le nom vient de Google (à défaut, le début de l'adresse).
    const registerWithGoogle = async (idToken: string, userType: 'Coach' | 'Adherent') => {
        if (userType === 'Adherent') {
            setUser((await authService.googleRegisterAdherent(idToken)).user);
            return;
        }
        const profile = readGoogleProfile(idToken);
        const name = profile?.name || profile?.email.split('@')[0] || '';
        const response = await authService.googleRegisterCoach({ idToken, name });
        setUser(response.user);
    };

    const logout = () => {
        // Disconnect SignalR before logging out
        signalRService.disconnect();
        authService.logout();
        setUser(null);
    };

    const value: AuthContextType = {
        user,
        isAuthenticated: !!user,
        isLoading,
        login,
        loginWithGoogle,
        registerWithGoogle,
        logout,
        setUser,
    };

    return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

// Custom hook to use auth context
export const useAuth = (): AuthContextType => {
    const context = useContext(AuthContext);
    if (context === undefined) {
        throw new Error('useAuth must be used within an AuthProvider');
    }
    return context;
};
