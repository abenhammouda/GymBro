import React, { useState } from 'react';
import { useNavigate, Link } from 'react-router-dom';
import { Mail, Lock, Dumbbell, User, Phone, Calendar, Ruler } from 'lucide-react';
import authService, { type AuthFlowError } from '../../services/auth.service';
import { homePath } from '../../services/session';
import { useAuth } from '../../contexts/AuthContext';
import Input from '../../components/ui/Input';
import Button from '../../components/ui/Button';
import GoogleButton, { AuthDivider, isGoogleSignInEnabled } from '../../components/auth/GoogleButton';
import type { RegisterCoachRequest, RegisterAdherentRequest } from '../../types';
import './SignUpPage.css';
import '../../components/auth/GoogleAuth.css';

type UserRole = 'Coach' | 'Adherent';

const SignUpPage: React.FC = () => {
    const navigate = useNavigate();
    const { registerWithGoogle } = useAuth();
    const [selectedRole, setSelectedRole] = useState<UserRole>('Coach');
    const [error, setError] = useState('');
    const [accountExists, setAccountExists] = useState(false);
    const [isLoading, setIsLoading] = useState(false);

    // Coach form data
    const [coachData, setCoachData] = useState<RegisterCoachRequest>({
        name: '',
        email: '',
        phoneNumber: '',
        password: '',
        bio: '',
        specialization: '',
    });

    // Adherent form data
    const [adherentData, setAdherentData] = useState<RegisterAdherentRequest>({
        name: '',
        email: '',
        password: '',
        dateOfBirth: '',
        gender: undefined,
        height: undefined,
    });

    const chooseRole = (role: UserRole) => {
        setSelectedRole(role);
        setAccountExists(false);
        setError('');
    };

    const handleCoachChange = (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>) => {
        setCoachData({
            ...coachData,
            [e.target.name]: e.target.value,
        });
        setError('');
    };

    const handleAdherentChange = (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
        const { name, value } = e.target;
        setAdherentData({
            ...adherentData,
            [name]: name === 'height' ? (value ? parseFloat(value) : undefined) : value,
        });
        setError('');
    };

    // Inscription en un clic : le compte est créé dès le retour de Google.
    const handleGoogleCredential = async (idToken: string) => {
        if (isLoading) return;
        setError('');
        setAccountExists(false);
        setIsLoading(true);
        try {
            await registerWithGoogle(idToken, selectedRole);
            navigate(homePath());
        } catch (err) {
            const e = err as AuthFlowError;
            if (e.code === 'account_exists') setAccountExists(true);
            else setError(e.message || 'Google sign-up failed. Please try again.');
        } finally {
            setIsLoading(false);
        }
    };

    const handleSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        setError('');
        setAccountExists(false);
        setIsLoading(true);

        try {
            if (selectedRole === 'Coach') {
                // Validate at least email or phone
                if (!coachData.email && !coachData.phoneNumber) {
                    setError('Please provide either an email or phone number');
                    setIsLoading(false);
                    return;
                }

                await authService.registerCoach(coachData);
                // Navigate to verification page with email/phone
                navigate('/verify', {
                    state: {
                        emailOrPhone: coachData.email || coachData.phoneNumber,
                        userType: 'Coach',
                    },
                });
            } else {
                await authService.registerAdherent(adherentData);
                // Navigate to verification page with email
                navigate('/verify', {
                    state: {
                        emailOrPhone: adherentData.email,
                        userType: 'Adherent',
                    },
                });
            }
        } catch (err: any) {
            setError(err.message || 'Registration failed. Please try again.');
        } finally {
            setIsLoading(false);
        }
    };

    return (
        <div className="signup-page">
            <div className="signup-page__container">
                <div className="signup-page__header">
                    <div className="signup-page__logo">
                        <Dumbbell size={40} className="signup-page__logo-icon" />
                        <h1 className="signup-page__logo-text">COACHFLOW</h1>
                    </div>
                    <h2 className="signup-page__title">Create Account</h2>
                    <p className="signup-page__subtitle">Join us and start your coaching journey</p>
                </div>

                {/* Role Selector */}
                <div className="signup-page__role-selector">
                    <button
                        type="button"
                        className={`signup-page__role-btn ${selectedRole === 'Coach' ? 'signup-page__role-btn--active' : ''}`}
                        onClick={() => chooseRole('Coach')}
                    >
                        I'm a Coach
                    </button>
                    <button
                        type="button"
                        className={`signup-page__role-btn ${selectedRole === 'Adherent' ? 'signup-page__role-btn--active' : ''}`}
                        onClick={() => chooseRole('Adherent')}
                    >
                        I'm an Adherent
                    </button>
                </div>

                {isGoogleSignInEnabled && (
                    <div className="signup-page__google">
                        <GoogleButton text="signup_with" onCredential={handleGoogleCredential} />
                        <AuthDivider />
                    </div>
                )}

                <form className="signup-page__form" onSubmit={handleSubmit}>
                    {error && <div className="signup-page__error">{error}</div>}
                    {accountExists && (
                        <div className="google-auth__notice" role="alert">
                            <span>You already have an account with this Google address.</span>
                            <Link to="/login">Sign in instead</Link>
                        </div>
                    )}

                    {selectedRole === 'Coach' ? (
                        <>
                            <Input
                                type="text"
                                name="name"
                                label="Full Name"
                                placeholder="Enter your full name"
                                value={coachData.name}
                                onChange={handleCoachChange}
                                leftIcon={<User size={18} />}
                                fullWidth
                                required
                            />

                            <Input
                                type="email"
                                name="email"
                                label="Email"
                                placeholder="Enter your email"
                                value={coachData.email}
                                onChange={handleCoachChange}
                                leftIcon={<Mail size={18} />}
                                fullWidth
                            />

                            <Input
                                type="tel"
                                name="phoneNumber"
                                label="Phone Number"
                                placeholder="Enter your phone number"
                                value={coachData.phoneNumber}
                                onChange={handleCoachChange}
                                leftIcon={<Phone size={18} />}
                                fullWidth
                            />

                            <Input
                                type="password"
                                name="password"
                                label="Password"
                                placeholder="Create a password"
                                value={coachData.password}
                                onChange={handleCoachChange}
                                leftIcon={<Lock size={18} />}
                                fullWidth
                                required
                            />

                            <div className="signup-page__input-group">
                                <label className="signup-page__label">Specialization</label>
                                <input
                                    type="text"
                                    name="specialization"
                                    placeholder="e.g., Weight Loss, Muscle Building"
                                    value={coachData.specialization}
                                    onChange={handleCoachChange}
                                    className="signup-page__input"
                                />
                            </div>

                            <div className="signup-page__input-group">
                                <label className="signup-page__label">Bio</label>
                                <textarea
                                    name="bio"
                                    placeholder="Tell us about yourself"
                                    value={coachData.bio}
                                    onChange={handleCoachChange}
                                    className="signup-page__textarea"
                                    rows={3}
                                />
                            </div>
                        </>
                    ) : (
                        <>
                            <Input
                                type="text"
                                name="name"
                                label="Full Name"
                                placeholder="Enter your full name"
                                value={adherentData.name}
                                onChange={handleAdherentChange}
                                leftIcon={<User size={18} />}
                                fullWidth
                                required
                            />

                            <Input
                                type="email"
                                name="email"
                                label="Email"
                                placeholder="Enter your email"
                                value={adherentData.email}
                                onChange={handleAdherentChange}
                                leftIcon={<Mail size={18} />}
                                fullWidth
                                required
                            />

                            <Input
                                type="password"
                                name="password"
                                label="Password"
                                placeholder="Create a password"
                                value={adherentData.password}
                                onChange={handleAdherentChange}
                                leftIcon={<Lock size={18} />}
                                fullWidth
                                required
                            />

                            <Input
                                type="date"
                                name="dateOfBirth"
                                label="Date of Birth"
                                value={adherentData.dateOfBirth}
                                onChange={handleAdherentChange}
                                leftIcon={<Calendar size={18} />}
                                fullWidth
                            />

                            <div className="signup-page__input-group">
                                <label className="signup-page__label">Gender</label>
                                <select
                                    name="gender"
                                    value={adherentData.gender || ''}
                                    onChange={handleAdherentChange}
                                    className="signup-page__select"
                                >
                                    <option value="">Select gender</option>
                                    <option value="Male">Male</option>
                                    <option value="Female">Female</option>
                                    <option value="Other">Other</option>
                                </select>
                            </div>

                            <Input
                                type="number"
                                name="height"
                                label="Height (cm)"
                                placeholder="Enter your height"
                                value={adherentData.height?.toString() || ''}
                                onChange={handleAdherentChange}
                                leftIcon={<Ruler size={18} />}
                                fullWidth
                            />
                        </>
                    )}

                    <Button type="submit" variant="primary" size="lg" fullWidth isLoading={isLoading}>
                        Sign Up
                    </Button>

                </form>

                <div className="signup-page__footer">
                    <p className="signup-page__footer-text">
                        Already have an account?{' '}
                        <Link to="/login" className="signup-page__link">
                            Sign in
                        </Link>
                    </p>
                </div>
            </div>
        </div>
    );
};

export default SignUpPage;
