import React from 'react';
import type { SharedHistory as SharedHistoryData } from '../../services/client.service';

const day = (iso: string) => new Date(iso).toLocaleDateString('fr-FR', { day: 'numeric', month: 'short', year: 'numeric' });

/** Suivi d'avant ce coach, limité à ce que l'adhérent a accepté de partager. */
const SharedHistory: React.FC<{ history: SharedHistoryData }> = ({ history }) => {
    const weights = history.progress.filter(p => p.weight != null);
    const photos = history.progress.flatMap(p => p.photos.map(photo => ({ ...photo, date: p.date })));
    if (!weights.length && !photos.length && !history.sessions.length)
        return <p className="invite-text">Aucune donnée d'avant ton suivi.</p>;
    return (
        <div className="shared-history">
            {weights.length > 0 && <p>Poids : {day(weights[0].date)}, {weights[0].weight} kg{weights.length > 1 && ` ; ${day(weights[weights.length - 1].date)}, ${weights[weights.length - 1].weight} kg`}</p>}
            {history.sessions.length > 0 && (
                <>
                    <p>{history.sessions.length} séance{history.sessions.length > 1 ? 's' : ''} faite{history.sessions.length > 1 ? 's' : ''}</p>
                    <ul>{history.sessions.slice(0, 5).map((s, n) => <li key={n}>{day(s.date)} : {s.name}</li>)}</ul>
                </>
            )}
            {photos.length > 0 && (
                <div className="intake-photos-grid">
                    {photos.map(p => (
                        <div key={p.progressPhotoId} className="intake-photo-card">
                            <img src={p.photoUrl} alt={`Photo du ${day(p.date)}`} />
                            <span className="intake-photo-label">{day(p.date)}</span>
                        </div>
                    ))}
                </div>
            )}
        </div>
    );
};

export default SharedHistory;
