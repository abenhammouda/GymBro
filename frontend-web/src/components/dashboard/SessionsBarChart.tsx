import React, { useEffect, useRef } from 'react';
import { Chart, BarController, BarElement, CategoryScale, LinearScale, Tooltip, Legend } from 'chart.js';

Chart.register(BarController, BarElement, CategoryScale, LinearScale, Tooltip, Legend);

export interface WeekSessionStats {
    label: string;
    completed: number;
    notCompleted: number;
}

interface SessionsBarChartProps {
    weeks: WeekSessionStats[];
}

/**
 * Stacked bars: one bar per week, completed sessions vs. the rest of what was planned.
 */
const SessionsBarChart: React.FC<SessionsBarChartProps> = ({ weeks }) => {
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const hasData = weeks.some(w => w.completed + w.notCompleted > 0);

    useEffect(() => {
        if (!canvasRef.current || !hasData) return;

        const css = getComputedStyle(document.documentElement);
        const textColor = css.getPropertyValue('--color-text-secondary').trim() || '#8B95A5';
        const gridColor = css.getPropertyValue('--color-border-light').trim() || '#E9ECEF';
        const restColor = css.getPropertyValue('--color-gray-300').trim() || '#DEE2E6';

        const chart = new Chart(canvasRef.current, {
            type: 'bar',
            data: {
                labels: weeks.map(w => w.label),
                datasets: [
                    {
                        label: 'Réalisées',
                        data: weeks.map(w => w.completed),
                        backgroundColor: '#4A90E2',
                        borderRadius: 4,
                        maxBarThickness: 48,
                    },
                    {
                        label: 'Non réalisées',
                        data: weeks.map(w => w.notCompleted),
                        backgroundColor: restColor,
                        borderRadius: 4,
                        maxBarThickness: 48,
                    },
                ],
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                scales: {
                    x: {
                        stacked: true,
                        grid: { display: false },
                        ticks: { color: textColor },
                    },
                    y: {
                        stacked: true,
                        beginAtZero: true,
                        grid: { color: gridColor },
                        ticks: { color: textColor, precision: 0 },
                    },
                },
                plugins: {
                    legend: {
                        position: 'bottom',
                        labels: { color: textColor, boxWidth: 12, boxHeight: 12, padding: 16 },
                    },
                    tooltip: { mode: 'index', intersect: false },
                },
            },
        });

        return () => chart.destroy();
    }, [weeks, hasData]);

    if (!hasData) {
        return (
            <div className="dashboard-page__empty">
                Aucune séance planifiée sur les 4 dernières semaines
            </div>
        );
    }

    return (
        <div className="dashboard-page__chart">
            <canvas ref={canvasRef} />
        </div>
    );
};

export default SessionsBarChart;
