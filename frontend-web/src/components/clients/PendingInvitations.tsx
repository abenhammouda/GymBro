import React, { useEffect, useState } from 'react';
import toast from 'react-hot-toast';
import { invitationError, invitationService } from '../../services/invitation.service';
import type { Invitation } from '../../services/invitation.service';
import './Invitations.css';

const day = (iso: string) => new Date(iso).toLocaleDateString('fr-FR', { day: 'numeric', month: 'long' });

const statusText = (i: Invitation) => {
    if (i.status === 'Declined') return 'Refusée';
    if (i.status === 'Expired') return `Expirée le ${day(i.expiresAt)}`;
    return `En attente jusqu'au ${day(i.expiresAt)}`;
};

/** Invitations sans réponse, refusées ou expirées des 30 derniers jours. Se recharge quand `version` change. */
const PendingInvitations: React.FC<{ version: number }> = ({ version }) => {
    const [items, setItems] = useState<Invitation[]>([]);
    const [confirmId, setConfirmId] = useState<number | null>(null);

    const [reload, setReload] = useState(0);

    useEffect(() => {
        let ignore = false;
        invitationService.getMine()
            .then(data => { if (!ignore) setItems(data); })
            .catch(err => { if (!ignore) toast.error(`Invitations : ${invitationError(err)}`, { id: 'invitations' }); });
        return () => { ignore = true; };
    }, [version, reload]);

    const remove = async (i: Invitation) => {
        try {
            await invitationService.cancel(i.invitationId);
            toast.success(i.status === 'Pending' ? 'Invitation annulée' : 'Invitation retirée');
        } catch (err) {
            toast.error(invitationError(err));
        }
        setConfirmId(null);
        setReload(n => n + 1);
    };

    if (items.length === 0) return null;
    return (
        <section className="invite-list" aria-label="Invitations">
            <h2>Invitations <span>{items.length}</span></h2>
            <ul>
                {items.map(i => (
                    <li key={i.invitationId}>
                        <div>
                            <strong>{i.firstName}</strong>
                            <small>{statusText(i)}</small>
                        </div>
                        {i.status !== 'Pending' ? (
                            <button type="button" onClick={() => remove(i)}>Retirer</button>
                        ) : confirmId === i.invitationId ? (
                            <span className="invite-list__confirm">
                                <button type="button" className="invite-list__danger" onClick={() => remove(i)}>Oui, annuler</button>
                                <button type="button" onClick={() => setConfirmId(null)}>Non</button>
                            </span>
                        ) : (
                            <button type="button" onClick={() => setConfirmId(i.invitationId)} aria-label={`Annuler l'invitation de ${i.firstName}`}>Annuler</button>
                        )}
                    </li>
                ))}
            </ul>
        </section>
    );
};

export default PendingInvitations;
