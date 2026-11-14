import React from 'react';
import Card, { CardHeader, CardBody } from '../../components/ui/Card';
import Avatar from '../../components/ui/Avatar';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import { TrendingUp, TrendingDown } from 'lucide-react';
import './ClientListWidget.css';

export interface DashboardClient {
    id: number;
    name: string;
    profilePictureUrl?: string;
    currentWeight?: number;
    weightChange?: number;
    goal?: string;
    status: 'Active' | 'Paused' | 'Inactive' | 'Completed' | 'Cancelled';
}

interface ClientListWidgetProps {
    clients: DashboardClient[];
    onViewAll?: () => void;
}

const STATUS_LABELS: Record<DashboardClient['status'], string> = {
    Active: 'Actif',
    Paused: 'En pause',
    Inactive: 'Inactif',
    Completed: 'Terminé',
    Cancelled: 'Annulé',
};

const ClientListWidget: React.FC<ClientListWidgetProps> = ({ clients, onViewAll }) => {
    const getWeightBadge = (change?: number) => {
        if (!change) return null;

        const isPositive = change > 0;
        return (
            <div className={`weight-change ${isPositive ? 'weight-change--up' : 'weight-change--down'}`}>
                {isPositive ? <TrendingUp size={14} /> : <TrendingDown size={14} />}
                <span>{Math.abs(change).toFixed(1)} kg</span>
            </div>
        );
    };

    const getStatusVariant = (status: DashboardClient['status']): 'success' | 'neutral' | 'warning' => {
        switch (status) {
            case 'Active':
                return 'success';
            case 'Paused':
                return 'warning';
            default:
                return 'neutral';
        }
    };

    return (
        <Card padding="lg">
            <CardHeader>
                <div className="client-list-widget__header">
                    <h3 className="client-list-widget__title">Clients récents</h3>
                    {onViewAll && (
                        <Button variant="ghost" size="sm" onClick={onViewAll}>
                            Voir tout
                        </Button>
                    )}
                </div>
            </CardHeader>
            <CardBody>
                {clients.length === 0 ? (
                    <div className="client-list-widget__empty">Aucun client pour le moment</div>
                ) : (
                    <div className="client-list-widget__list">
                        {clients.map((client) => (
                            <div key={client.id} className="client-list-widget__item">
                                <Avatar src={client.profilePictureUrl} name={client.name} size="md" />
                                <div className="client-list-widget__info">
                                    <div className="client-list-widget__name">{client.name}</div>
                                    {client.goal && (
                                        <div className="client-list-widget__program">{client.goal}</div>
                                    )}
                                </div>
                                <div className="client-list-widget__metrics">
                                    {client.currentWeight != null && (
                                        <div className="client-list-widget__weight">
                                            <Badge variant="success" size="sm">
                                                {client.currentWeight} kg
                                            </Badge>
                                        </div>
                                    )}
                                    {getWeightBadge(client.weightChange)}
                                </div>
                                <Badge variant={getStatusVariant(client.status)} size="sm">
                                    {STATUS_LABELS[client.status] ?? client.status}
                                </Badge>
                            </div>
                        ))}
                    </div>
                )}
            </CardBody>
        </Card>
    );
};

export default ClientListWidget;
