import React, { useState } from 'react';
import { Check, Copy, Link as LinkIcon, Mail } from 'lucide-react';
import toast from 'react-hot-toast';
import Modal from '../ui/Modal';
import Input from '../ui/Input';
import Button from '../ui/Button';
import { invitationError, invitationLink, invitationService } from '../../services/invitation.service';
import type { CreatedInvitation } from '../../services/invitation.service';
import './Invitations.css';

interface InviteClientModalProps {
    onClose: () => void;
    onCreated: () => void;
}

const today = () => {
    const d = new Date();
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

const InviteClientModal: React.FC<InviteClientModalProps> = ({ onClose, onCreated }) => {
    const [form, setForm] = useState({ firstName: '', email: '', startDate: today(), plannedEndDate: '', message: '' });
    const [created, setCreated] = useState<CreatedInvitation | null>(null);
    const [copied, setCopied] = useState(false);
    const [error, setError] = useState('');
    const [saving, setSaving] = useState(false);

    const set = (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => {
        setForm(f => ({ ...f, [e.target.name]: e.target.value }));
        setError('');
    };

    const submit = async (e: React.FormEvent) => {
        e.preventDefault();
        setSaving(true);
        setError('');
        try {
            setCreated(await invitationService.create({
                firstName: form.firstName.trim(),
                email: form.email.trim() || undefined,
                message: form.message.trim() || undefined,
                startDate: form.startDate || undefined,
                plannedEndDate: form.plannedEndDate || undefined,
            }));
            onCreated();
        } catch (err) {
            setError(invitationError(err));
        } finally {
            setSaving(false);
        }
    };

    const copy = async (link: string) => {
        try {
            await navigator.clipboard.writeText(link);
            setCopied(true);
        } catch {
            toast.error('Copie impossible : sélectionne le lien et copie-le.');
        }
    };

    if (created) {
        const link = invitationLink(created.token);
        return (
            <Modal isOpen onClose={onClose} title="Invitation prête">
                <div className="invite-form">
                    <p className="invite-text">
                        {created.emailSent
                            ? `L'e-mail est parti à ${created.email}. Tu peux aussi envoyer ce lien toi-même.`
                            : created.email
                                ? `L'e-mail à ${created.email} n'a pas pu partir. Envoie ce lien toi-même.`
                                : `Envoie ce lien à ${created.firstName} par WhatsApp ou SMS.`}
                    </p>
                    <div className="invite-link">
                        <input id="invite-link" aria-label="Lien d'invitation" value={link} readOnly onFocus={e => e.target.select()} />
                        <Button type="button" onClick={() => copy(link)}>
                            {copied ? <Check size={16} /> : <Copy size={16} />} {copied ? 'Copié' : 'Copier'}
                        </Button>
                    </div>
                    <p className="invite-note">
                        Copie-le maintenant : il ne sera plus affiché. Il est valable 7 jours et ne sert qu'une fois.
                    </p>
                    <Button type="button" variant="secondary" fullWidth onClick={onClose}>Terminer</Button>
                </div>
            </Modal>
        );
    }

    const hasEmail = form.email.trim().length > 0;
    return (
        <Modal isOpen onClose={onClose} title="Inviter un adhérent">
            <form className="invite-form" onSubmit={submit}>
                <p className="invite-text">Ton adhérent reçoit un lien. Le suivi démarre seulement quand il accepte.</p>
                {error && <div className="invite-error" role="alert">{error}</div>}
                <div className="invite-grid">
                    <Input id="invite-first-name" name="firstName" label="Prénom" value={form.firstName} onChange={set} maxLength={80} fullWidth required autoFocus />
                    <Input id="invite-email" name="email" type="email" label="E-mail (facultatif)" value={form.email} onChange={set} maxLength={255} fullWidth />
                    <Input id="invite-start" name="startDate" type="date" label="Début du suivi" value={form.startDate} onChange={set} fullWidth />
                    <Input id="invite-end" name="plannedEndDate" type="date" label="Fin prévue (facultatif)" value={form.plannedEndDate} min={form.startDate} onChange={set} fullWidth />
                </div>
                <label className="invite-area" htmlFor="invite-message">
                    <span>Message (facultatif)</span>
                    <textarea id="invite-message" name="message" rows={3} maxLength={500} value={form.message} onChange={set} placeholder="Un mot pour ton adhérent" />
                </label>
                <Button type="submit" size="lg" fullWidth isLoading={saving}>
                    {hasEmail ? <Mail size={18} /> : <LinkIcon size={18} />} {hasEmail ? "Envoyer l'invitation" : 'Créer le lien'}
                </Button>
                <p className="invite-note">Le lien est valable 7 jours et ne sert qu'une fois. Tu peux l'annuler tant qu'il n'est pas accepté.</p>
            </form>
        </Modal>
    );
};

export default InviteClientModal;
