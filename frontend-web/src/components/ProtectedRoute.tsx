import React from 'react';
import { Navigate } from 'react-router-dom';
import { useAuth } from '../contexts/AuthContext';
import { homePath } from '../services/session';
import ChatPopup from './ChatPopup';

interface ProtectedRouteProps {
    children: React.ReactElement;
    role?: 'Coach' | 'Adherent';
}

const ProtectedRoute: React.FC<ProtectedRouteProps> = ({ children, role = 'Coach' }) => {
    const { isAuthenticated, isLoading } = useAuth();

    if (isLoading) {
        return (
            <div style={{
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                minHeight: '100vh'
            }}>
                Loading...
            </div>
        );
    }

    if (!isAuthenticated) {
        return <Navigate to="/login" replace />;
    }

    // Confort d'affichage seulement : les droits sont vérifiés par l'API.
    if ((homePath() === '/espace') !== (role === 'Adherent')) {
        return <Navigate to={homePath()} replace />;
    }

    return role === 'Coach' ? <>{children}<ChatPopup /></> : children;
};

export default ProtectedRoute;
