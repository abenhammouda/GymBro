import React, { useEffect, useState } from 'react';
import { useNavigate, Link } from 'react-router-dom';
import { Mail, Lock, KeyRound, Dumbbell } from 'lucide-react';
import authService, { type AuthFlowError } from '../../services/auth.service';
import Input from '../../components/ui/Input';
import Button from '../../components/ui/Button';
import './LoginPage.css';
import '../../components/auth/GoogleAuth.css';

// B-007 : mot de passe oublié (coachs). Étape 1 : l'e-mail ; étape 2 : le code reçu et le nouveau mot de passe.
const RESEND_SECONDS = 60;
const MIN_PASSWORD = 8;

const ForgotPasswordPage: React.FC = () => {
    const navigate = useNavigate();
    const [step, setStep] = useState<'email' | 'code'>('email');
    const [email, setEmail] = useState('');
    const [code, setCode] = useState('');
    const [password, setPassword] = useState('');
    const [confirm, setConfirm] = useState('');
    const [error, setError] = useState('');
    const [info, setInfo] = useState('');
    const [isLoading, setIsLoading] = useState(false);
    const [resendIn, setResendIn] = useState(0);

    useEffect(() => {
        if (resendIn <= 0) return;
        const timer = setTimeout(() => setResendIn((s) => s - 1), 1000);
        return () => clearTimeout(timer);
    }, [resendIn]);

    const sendCode = async () => {
        setError('');
        setIsLoading(true);
        try {
            await authService.forgotPassword(email.trim());
            setStep('code');
            setInfo(`If a coach account exists for ${email.trim()}, a 6-digit code has been sent. It expires in 10 minutes.`);
            setResendIn(RESEND_SECONDS);
        } catch (err) {
            setError((err as Error).message);
        } finally {
            setIsLoading(false);
        }
    };

    const handleEmailSubmit = (e: React.FormEvent) => {
        e.preventDefault();
        void sendCode();
    };

    const handleResetSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        setError('');
        if (password.length < MIN_PASSWORD) {
            setError(`Password must be at least ${MIN_PASSWORD} characters.`);
            return;
        }
        if (password !== confirm) {
            setError('The two passwords do not match.');
            return;
        }
        setIsLoading(true);
        try {
            const message = await authService.resetPassword(email.trim(), code.trim(), password);
            navigate('/login', { state: { message } });
        } catch (err) {
            const e = err as AuthFlowError;
            if (e.code === 'code_expired' || e.code === 'too_many_attempts') {
                setCode('');
                setResendIn(0);
            }
            setError(e.message);
        } finally {
            setIsLoading(false);
        }
    };

    return (
        <div className="login-page">
            <div className="login-page__container">
                <div className="login-page__header">
                    <div className="login-page__logo">
                        <Dumbbell size={40} className="login-page__logo-icon" />
                        <h1 className="login-page__logo-text">COACHFLOW</h1>
                    </div>
                    <h2 className="login-page__title">Forgot password</h2>
                    <p className="login-page__subtitle">
                        {step === 'email'
                            ? 'Enter your coach email and we will send you a code.'
                            : 'Enter the code you received and choose a new password.'}
                    </p>
                </div>

                {step === 'email' ? (
                    <form className="login-page__form" onSubmit={handleEmailSubmit}>
                        {error && <div className="login-page__error">{error}</div>}
                        <Input
                            type="email"
                            name="email"
                            label="Email"
                            placeholder="Enter your email"
                            value={email}
                            onChange={(e) => { setEmail(e.target.value); setError(''); }}
                            leftIcon={<Mail size={18} />}
                            autoComplete="email"
                            fullWidth
                            required
                        />
                        <Button type="submit" variant="primary" size="lg" fullWidth isLoading={isLoading}>
                            Send code
                        </Button>
                    </form>
                ) : (
                    <form className="login-page__form" onSubmit={handleResetSubmit}>
                        {info && <div className="google-auth__success">{info}</div>}
                        {error && <div className="login-page__error">{error}</div>}
                        <Input
                            type="text"
                            name="code"
                            label="Code"
                            placeholder="6-digit code"
                            value={code}
                            onChange={(e) => { setCode(e.target.value.replace(/\D/g, '').slice(0, 6)); setError(''); }}
                            leftIcon={<KeyRound size={18} />}
                            inputMode="numeric"
                            autoComplete="one-time-code"
                            fullWidth
                            required
                        />
                        <Input
                            type="password"
                            name="newPassword"
                            label="New password"
                            placeholder={`At least ${MIN_PASSWORD} characters`}
                            value={password}
                            onChange={(e) => { setPassword(e.target.value); setError(''); }}
                            leftIcon={<Lock size={18} />}
                            autoComplete="new-password"
                            fullWidth
                            required
                        />
                        <Input
                            type="password"
                            name="confirmPassword"
                            label="Confirm new password"
                            placeholder="Repeat the new password"
                            value={confirm}
                            onChange={(e) => { setConfirm(e.target.value); setError(''); }}
                            leftIcon={<Lock size={18} />}
                            autoComplete="new-password"
                            fullWidth
                            required
                        />
                        <Button type="submit" variant="primary" size="lg" fullWidth isLoading={isLoading}>
                            Change password
                        </Button>
                        <p className="login-page__footer-text">
                            Didn't get it?{' '}
                            {resendIn > 0 ? (
                                <span>Send again in {resendIn}s</span>
                            ) : (
                                <button type="button" className="google-auth__link-btn" onClick={() => void sendCode()} disabled={isLoading}>
                                    Send a new code
                                </button>
                            )}
                            {' · '}
                            <button type="button" className="google-auth__link-btn" onClick={() => { setStep('email'); setError(''); setInfo(''); }}>
                                Change email
                            </button>
                        </p>
                    </form>
                )}

                <div className="login-page__footer">
                    <p className="login-page__footer-text">
                        Remembered it?{' '}
                        <Link to="/login" className="login-page__link">
                            Back to sign in
                        </Link>
                    </p>
                </div>
            </div>
        </div>
    );
};

export default ForgotPasswordPage;
