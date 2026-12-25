import React, { useEffect, useState } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import { Dumbbell, House, LogOut, MessageCircle, Moon, Sun, UserRound, UtensilsCrossed } from 'lucide-react';
import { Toaster } from 'react-hot-toast';
import Avatar from '../ui/Avatar';
import { useAuth } from '../../contexts/AuthContext';
import { useTheme } from '../../contexts/ThemeContext';
import signalRService from '../../services/signalr.service';
import { mySpaceService } from '../../services/mySpace.service';
import './Adherent.css';

// « Mon suivi » s'ajoute à l'étape 3 de B-012. `short` : libellé sur téléphone.
const MENU = [
    { to: '/espace', label: 'Accueil', short: 'Accueil', icon: House, end: true },
    { to: '/espace/programme', label: 'Mon programme', short: 'Programme', icon: Dumbbell, end: false },
    { to: '/espace/repas', label: 'Mes repas', short: 'Repas', icon: UtensilsCrossed, end: false },
    { to: '/espace/messages', label: 'Messages', short: 'Messages', icon: MessageCircle, end: false },
    { to: '/espace/coach', label: 'Mon coach', short: 'Coach', icon: UserRound, end: false },
];

/** Messages non lus du coach en cours, tenus à jour en direct. */
const useUnread = () => {
    const [count, setCount] = useState(0);
    useEffect(() => {
        let ignore = false;
        const refresh = () => {
            mySpaceService.getUnreadCount().then(n => { if (!ignore) setCount(n); }).catch(() => { /* garde la valeur affichée */ });
        };
        const stops = ['ReceiveMessage', 'ConversationRead', 'Reconnected'].map(event => signalRService.on(event, refresh));
        signalRService.connect();
        refresh();
        return () => { ignore = true; stops.forEach(stop => stop()); };
    }, []);
    return count;
};

interface AdherentLayoutProps {
    title: string;
    subtitle?: string;
    children: React.ReactNode;
}

const AdherentLayout: React.FC<AdherentLayoutProps> = ({ title, subtitle, children }) => {
    const { user, logout } = useAuth();
    const { theme, toggleTheme } = useTheme();
    const navigate = useNavigate();
    const name = user?.name ?? '';
    const unread = useUnread();

    return (
        <div className="adh">
            <nav className="adh__nav" aria-label="Menu">
                <div className="adh__logo"><Dumbbell size={26} aria-hidden /> COACHFLOW</div>
                {MENU.map(({ to, label, short, icon: Icon, end }) => (
                    <NavLink key={to} to={to} end={end}>
                        <Icon size={20} aria-hidden />
                        <span className="adh__long">{label}</span><span className="adh__short">{short}</span>
                        {to === '/espace/messages' && unread > 0 && (
                            <span className="adh__badge">{unread > 99 ? '99+' : unread}<span className="adh-sr"> non lus</span></span>
                        )}
                    </NavLink>
                ))}
            </nav>
            <div className="adh__page">
                <header className="adh__header">
                    <div className="adh__title">
                        <h1>{title}</h1>
                        {subtitle && <p>{subtitle}</p>}
                    </div>
                    <div className="adh__me">
                        <button type="button" className="adh__icon" onClick={toggleTheme}
                            aria-label={theme === 'dark' ? 'Passer en mode clair' : 'Passer en mode sombre'}>
                            {theme === 'dark' ? <Sun size={20} /> : <Moon size={20} />}
                        </button>
                        <button type="button" className="adh__icon" aria-label="Me déconnecter" title="Me déconnecter"
                            onClick={() => { logout(); navigate('/login'); }}>
                            <LogOut size={20} />
                        </button>
                        <Avatar name={name} size="md" />
                        <span className="adh__name">{name.split(' ')[0]}</span>
                    </div>
                </header>
                <main className="adh__main">{children}</main>
            </div>
            <Toaster position="top-center" />
        </div>
    );
};

export default AdherentLayout;
