import React, { useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { addWeeks, endOfWeek, format, startOfWeek } from 'date-fns';
import { fr } from 'date-fns/locale';
import MainLayout from '../components/layout/MainLayout';
import Card, { CardHeader, CardBody } from '../components/ui/Card';
import ClientListWidget, { type DashboardClient } from '../components/dashboard/ClientListWidget';
import SessionsBarChart, { type WeekSessionStats } from '../components/dashboard/SessionsBarChart';
import ChatPopup from '../components/ChatPopup';
import { clientService, type ClientSummary } from '../services/client.service';
import { scheduledWorkoutSessionService } from '../services/scheduledWorkoutSession.service';
import type { ScheduledWorkoutSession } from '../types';
import './DashboardPage.css';

const WEEKS_SHOWN = 4;
const RECENT_CLIENTS_SHOWN = 5;
const WEEK_OPTIONS = { weekStartsOn: 1 as const };

/** Latest reported weight and its difference with the intake weight, for one client. */
const loadWeight = async (client: ClientSummary): Promise<Pick<DashboardClient, 'currentWeight' | 'weightChange'>> => {
    try {
        const reports = await clientService.getWeeklyProgress(client.coachClientId);
        const latest = reports
            .filter(r => r.currentWeight != null)
            .sort((a, b) => b.weekNumber - a.weekNumber)[0];
        if (!latest) return { currentWeight: client.lastWeight };
        return {
            currentWeight: latest.currentWeight,
            weightChange: client.lastWeight != null ? latest.currentWeight! - client.lastWeight : undefined,
        };
    } catch {
        return { currentWeight: client.lastWeight };
    }
};

const DashboardPage: React.FC = () => {
    const navigate = useNavigate();
    const [clients, setClients] = useState<ClientSummary[]>([]);
    const [recentClients, setRecentClients] = useState<DashboardClient[]>([]);
    const [sessions, setSessions] = useState<ScheduledWorkoutSession[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    // Monday of each displayed week, oldest first; the last one is the current week.
    const weekStarts = useMemo(() => {
        const currentWeek = startOfWeek(new Date(), WEEK_OPTIONS);
        return Array.from({ length: WEEKS_SHOWN }, (_, i) => addWeeks(currentWeek, i - (WEEKS_SHOWN - 1)));
    }, []);

    useEffect(() => {
        let cancelled = false;

        const load = async () => {
            const rangeStart = weekStarts[0];
            const rangeEnd = endOfWeek(weekStarts[WEEKS_SHOWN - 1], WEEK_OPTIONS);

            const [clientsResult, sessionsResult] = await Promise.allSettled([
                clientService.getMyClients(),
                scheduledWorkoutSessionService.getScheduledSessionsByCoach(rangeStart, rangeEnd),
            ]);
            if (cancelled) return;

            if (clientsResult.status === 'rejected' || sessionsResult.status === 'rejected') {
                setError('Certaines données n\'ont pas pu être chargées.');
            }

            if (sessionsResult.status === 'fulfilled') {
                setSessions(sessionsResult.value);
            }

            if (clientsResult.status === 'fulfilled') {
                const all = clientsResult.value;
                setClients(all);

                const recent = [...all]
                    .sort((a, b) => new Date(b.startDate).getTime() - new Date(a.startDate).getTime())
                    .slice(0, RECENT_CLIENTS_SHOWN);
                const weights = await Promise.all(recent.map(loadWeight));
                if (cancelled) return;

                setRecentClients(recent.map((c, i) => ({
                    id: c.coachClientId,
                    name: c.adherentName,
                    profilePictureUrl: c.profilePicture,
                    goal: c.goalSummary,
                    status: c.status,
                    ...weights[i],
                })));
            }

            setLoading(false);
        };

        load();
        return () => { cancelled = true; };
    }, [weekStarts]);

    const weekStats: WeekSessionStats[] = useMemo(() => weekStarts.map(weekStart => {
        const weekEnd = endOfWeek(weekStart, WEEK_OPTIONS);
        const inWeek = sessions.filter(s => {
            const date = new Date(s.scheduledDate);
            return s.status !== 'cancelled' && date >= weekStart && date <= weekEnd;
        });
        const completed = inWeek.filter(s => s.status === 'completed').length;
        return {
            label: format(weekStart, "'Sem.' d MMM", { locale: fr }),
            completed,
            notCompleted: inWeek.length - completed,
        };
    }), [sessions, weekStarts]);

    const activeClients = clients.filter(c => c.status === 'Active').length;
    const thisWeek = weekStats[WEEKS_SHOWN - 1];
    const thisWeekTotal = thisWeek.completed + thisWeek.notCompleted;

    // Completion rate only counts sessions whose date has passed.
    const now = new Date();
    const pastSessions = sessions.filter(s => s.status !== 'cancelled' && new Date(s.scheduledDate) <= now);
    const completionRate = pastSessions.length > 0
        ? Math.round((pastSessions.filter(s => s.status === 'completed').length / pastSessions.length) * 100)
        : null;

    const stats = [
        { label: 'Clients actifs', value: `${activeClients}`, hint: `sur ${clients.length} au total` },
        { label: 'Séances cette semaine', value: `${thisWeek.completed} / ${thisWeekTotal}`, hint: 'réalisées / planifiées' },
        { label: 'Taux de réalisation', value: completionRate != null ? `${completionRate} %` : '–', hint: `${WEEKS_SHOWN} dernières semaines` },
    ];

    return (
        <MainLayout>
            <div className="dashboard-page">
                <div className="dashboard-page__header">
                    <h1 className="dashboard-page__title">Tableau de bord</h1>
                    <p className="dashboard-page__subtitle">
                        Vue d'ensemble de votre activité de coaching.
                    </p>
                </div>

                {error && <div className="dashboard-page__error">{error}</div>}

                {loading ? (
                    <div className="dashboard-page__empty">Chargement…</div>
                ) : (
                    <>
                        <div className="dashboard-page__stats">
                            {stats.map(stat => (
                                <Card key={stat.label} padding="lg">
                                    <div className="dashboard-page__stat-label">{stat.label}</div>
                                    <div className="dashboard-page__stat-value">{stat.value}</div>
                                    <div className="dashboard-page__stat-hint">{stat.hint}</div>
                                </Card>
                            ))}
                        </div>

                        <div className="dashboard-page__grid">
                            <div className="dashboard-page__section">
                                <ClientListWidget clients={recentClients} onViewAll={() => navigate('/clients')} />
                            </div>

                            <div className="dashboard-page__section">
                                <Card padding="lg">
                                    <CardHeader>
                                        <h3 className="dashboard-page__card-title">Séances par semaine</h3>
                                    </CardHeader>
                                    <CardBody>
                                        <SessionsBarChart weeks={weekStats} />
                                    </CardBody>
                                </Card>
                            </div>
                        </div>
                    </>
                )}
            </div>

            {/* Chat Popup */}
            <ChatPopup />
        </MainLayout>
    );
};

export default DashboardPage;
