import React, { useEffect, useRef, useState } from 'react';

/**
 * Bouton officiel « Google Identity Services ». Renvoie l'ID token Google (credential) au parent,
 * qui l'envoie au backend pour vérification. Rien ne s'affiche si VITE_GOOGLE_CLIENT_ID est vide.
 */

const CLIENT_ID = (import.meta.env.VITE_GOOGLE_CLIENT_ID as string | undefined)?.trim() ?? '';
const SCRIPT_SRC = 'https://accounts.google.com/gsi/client';

export const isGoogleSignInEnabled = CLIENT_ID.length > 0;

interface GoogleCredentialResponse { credential: string }
interface GoogleIdApi {
    initialize: (config: { client_id: string; callback: (r: GoogleCredentialResponse) => void; ux_mode?: 'popup' }) => void;
    renderButton: (el: HTMLElement, options: Record<string, unknown>) => void;
}
declare global {
    interface Window { google?: { accounts: { id: GoogleIdApi } } }
}

let scriptPromise: Promise<void> | null = null;
const loadGoogleScript = (): Promise<void> => {
    if (window.google?.accounts?.id) return Promise.resolve();
    if (!scriptPromise) {
        scriptPromise = new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = SCRIPT_SRC;
            script.async = true;
            script.defer = true;
            script.onload = () => resolve();
            script.onerror = () => {
                scriptPromise = null;
                reject(new Error('Google sign-in could not be loaded'));
            };
            document.head.appendChild(script);
        });
    }
    return scriptPromise;
};

interface GoogleButtonProps {
    /** « continue_with » sur la connexion, « signup_with » sur l'inscription. */
    text: 'continue_with' | 'signup_with' | 'signin_with';
    onCredential: (idToken: string) => void;
}

const GoogleButton: React.FC<GoogleButtonProps> = ({ text, onCredential }) => {
    const ref = useRef<HTMLDivElement>(null);
    const callbackRef = useRef(onCredential);
    const [loadError, setLoadError] = useState('');
    callbackRef.current = onCredential;

    useEffect(() => {
        if (!isGoogleSignInEnabled) return;
        let cancelled = false;
        loadGoogleScript()
            .then(() => {
                if (cancelled || !ref.current || !window.google) return;
                window.google.accounts.id.initialize({
                    client_id: CLIENT_ID,
                    callback: (r) => callbackRef.current(r.credential),
                    ux_mode: 'popup',
                });
                window.google.accounts.id.renderButton(ref.current, {
                    type: 'standard',
                    theme: 'outline',
                    size: 'large',
                    shape: 'rectangular',
                    text,
                    logo_alignment: 'center',
                    width: Math.min(ref.current.clientWidth || 360, 400),
                });
            })
            .catch((e: Error) => !cancelled && setLoadError(e.message));
        return () => { cancelled = true; };
    }, [text]);

    if (!isGoogleSignInEnabled) return null;
    return (
        <div className="google-auth">
            <div ref={ref} className="google-auth__button" />
            {loadError && <p className="google-auth__error">{loadError}</p>}
        </div>
    );
};

/** Nom et e-mail lus dans l'ID token, pour préremplir le formulaire (le backend revérifie le jeton). */
export const readGoogleProfile = (idToken: string): { name: string; email: string; picture?: string } | null => {
    try {
        const part = idToken.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
        const json = decodeURIComponent(
            atob(part.padEnd(part.length + ((4 - (part.length % 4)) % 4), '='))
                .split('')
                .map((c) => '%' + c.charCodeAt(0).toString(16).padStart(2, '0'))
                .join('')
        );
        const payload = JSON.parse(json);
        return { name: payload.name ?? '', email: payload.email ?? '', picture: payload.picture };
    } catch {
        return null;
    }
};

export const AuthDivider: React.FC<{ label?: string }> = ({ label = 'or' }) => (
    <div className="google-auth__divider"><span>{label}</span></div>
);

export default GoogleButton;
