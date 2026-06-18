import React, { useEffect, useState } from 'react';
import {
    issueSigned,
    proveSigned,
    verifySigned,
    listAuthorities,
    trustAuthority,
    untrustAuthority,
} from '../api';

const METRICS = [
    'cholesterol_ldl',
    'cholesterol_hdl',
    'cholesterol_total',
    'glucose_fasting',
    'hba1c',
    'triglycerides',
    'hemoglobin',
];

const short = (s, n = 22) => (s && s.length > n ? `${s.slice(0, n)}\u2026` : s);

const CheckIcon = (
    <svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"></path>
        <polyline points="22 4 12 14.01 9 11.01"></polyline>
    </svg>
);

const XIcon = (
    <svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <circle cx="12" cy="12" r="10"></circle>
        <line x1="15" y1="9" x2="9" y2="15"></line>
        <line x1="9" y1="9" x2="15" y2="15"></line>
    </svg>
);

const stepStyle = {
    padding: '16px',
    border: '1px solid var(--border-color)',
    borderRadius: '8px',
    marginBottom: '16px',
    backgroundColor: 'var(--secondary-bg)',
};

const authorityRow = {
    display: 'flex',
    justifyContent: 'space-between',
    alignItems: 'center',
    gap: '8px',
    padding: '8px 0',
    borderBottom: '1px solid var(--border-color)',
};

const pill = (ok) => ({
    marginLeft: '8px',
    padding: '2px 8px',
    borderRadius: '999px',
    fontSize: '12px',
    fontWeight: 700,
    color: '#fff',
    backgroundColor: ok ? '#16a34a' : '#dc2626',
});

const SignedDemo = () => {
    const [value, setValue] = useState(150);
    const [metric, setMetric] = useState('cholesterol_ldl');
    const [threshold, setThreshold] = useState(200);

    const [record, setRecord] = useState(null);
    const [opening, setOpening] = useState(null);
    const [proof, setProof] = useState(null);
    const [verifyResult, setVerifyResult] = useState(null);

    const [authorities, setAuthorities] = useState([]);
    const [error, setError] = useState(null);
    const [busy, setBusy] = useState('');

    const loadAuthorities = async () => {
        try {
            const { data } = await listAuthorities();
            setAuthorities(data);
        } catch (e) {
            setError(e.response?.data || e.message);
        }
    };

    useEffect(() => {
        loadAuthorities();
    }, []);

    const issuerTrusted =
        !!record && authorities.some((a) => a.publicKeyB64 === record.issuerPublicKey);

    const doIssue = async () => {
        setBusy('issue');
        setError(null);
        setProof(null);
        setVerifyResult(null);
        try {
            const { data } = await issueSigned(value, metric);
            setRecord(data.record);
            setOpening(data.opening);
            await loadAuthorities();
        } catch (e) {
            setError(e.response?.data || e.message);
        } finally {
            setBusy('');
        }
    };

    const doProve = async () => {
        setBusy('prove');
        setError(null);
        setVerifyResult(null);
        try {
            const { data } = await proveSigned(record, opening.value, opening.blindingB64, threshold);
            setProof({ commitmentVPrime: data.commitmentVPrime, proof: data.proof });
        } catch (e) {
            setError(e.response?.data || e.message);
        } finally {
            setBusy('');
        }
    };

    const doVerify = async () => {
        if (!proof) return;
        setBusy('verify');
        setError(null);
        try {
            const { data } = await verifySigned(record, proof.commitmentVPrime, proof.proof, threshold);
            setVerifyResult(data);
        } catch (e) {
            setError(e.response?.data || e.message);
        } finally {
            setBusy('');
        }
    };

    const reverifyIfProven = async () => {
        if (!proof) return;
        try {
            const { data } = await verifySigned(record, proof.commitmentVPrime, proof.proof, threshold);
            setVerifyResult(data);
        } catch (e) {
            setError(e.response?.data || e.message);
        }
    };

    const revoke = async (fingerprint) => {
        setBusy('authorities');
        setError(null);
        try {
            await untrustAuthority(fingerprint);
            await loadAuthorities();
            await reverifyIfProven();
        } catch (e) {
            setError(e.response?.data || e.message);
        } finally {
            setBusy('');
        }
    };

    const retrust = async () => {
        if (!record) return;
        setBusy('authorities');
        setError(null);
        try {
            await trustAuthority(record.issuerId, record.issuerPublicKey);
            await loadAuthorities();
            await reverifyIfProven();
        } catch (e) {
            setError(e.response?.data || e.message);
        } finally {
            setBusy('');
        }
    };

    return (
        <div className="page-centered">
            <div className="card fade-in" style={{ maxWidth: '960px', width: '100%' }}>
                <h2>Trusted Issuer &amp; Signature Binding</h2>
                <p className="subtitle">
                    Prove a value is below a threshold <em>and</em> that the document was signed by a
                    whitelisted authority. Revoke the authority to watch verification flip to rejected.
                    <span className="protocol-badge">Pedersen ZKP (M1&ndash;M7) + ECDSA</span>
                </p>

                <div style={{ display: 'flex', gap: '24px', flexWrap: 'wrap' }}>
                    {}
                    <div style={{ flex: '1 1 380px', minWidth: '300px' }}>
                        <div style={stepStyle}>
                            <h3 style={{ marginTop: 0 }}>1 &middot; Issue a signed record</h3>
                            <div className="form-row">
                                <div className="form-group">
                                    <label>Value (private)</label>
                                    <input
                                        type="number"
                                        className="modern-input"
                                        value={value}
                                        onChange={(e) => setValue(e.target.value)}
                                    />
                                </div>
                                <div className="form-group">
                                    <label>Metric</label>
                                    <select
                                        className="modern-input"
                                        value={metric}
                                        onChange={(e) => setMetric(e.target.value)}
                                    >
                                        {METRICS.map((m) => (
                                            <option key={m} value={m}>{m}</option>
                                        ))}
                                    </select>
                                </div>
                            </div>
                            <button className="primary-btn" disabled={busy === 'issue'} onClick={doIssue}>
                                {busy === 'issue' ? 'Issuing\u2026' : 'Issue signed record'}
                            </button>

                            {record && (
                                <div style={{ marginTop: '12px', fontSize: '14px' }}>
                                    <div>
                                        <span className="detail-label">Issuer:</span> {record.issuerId}
                                        <span style={pill(issuerTrusted)}>
                                            {issuerTrusted ? 'whitelisted' : 'not whitelisted'}
                                        </span>
                                    </div>
                                    <div style={{ marginTop: '4px' }}>
                                        <span className="detail-label">Commitment:</span>{' '}
                                        <code>{short(record.commitmentC)}</code>
                                    </div>
                                    <div style={{ marginTop: '4px' }}>
                                        <span className="detail-label">Signature:</span>{' '}
                                        <code>{short(record.signature)}</code>
                                    </div>
                                </div>
                            )}
                        </div>

                        <div style={{ ...stepStyle, opacity: record ? 1 : 0.5 }}>
                            <h3 style={{ marginTop: 0 }}>2 &middot; Generate bound proof</h3>
                            <div className="form-group">
                                <label>Threshold (public)</label>
                                <input
                                    type="number"
                                    className="modern-input"
                                    value={threshold}
                                    disabled={!record}
                                    onChange={(e) => setThreshold(e.target.value)}
                                />
                            </div>
                            <button className="primary-btn" disabled={!record || busy === 'prove'} onClick={doProve}>
                                {busy === 'prove' ? 'Proving\u2026' : 'Generate bound proof'}
                            </button>
                            {proof && (
                                <p className="hint">
                                    &#10003; Proof bound to the signature ({proof.proof.bitCommitments.length} digit
                                    commitments).
                                </p>
                            )}
                        </div>

                        <div style={{ ...stepStyle, opacity: proof ? 1 : 0.5, marginBottom: 0 }}>
                            <h3 style={{ marginTop: 0 }}>3 &middot; Verify signature + proof</h3>
                            <button className="primary-btn" disabled={!proof || busy === 'verify'} onClick={doVerify}>
                                {busy === 'verify' ? 'Verifying\u2026' : 'Verify'}
                            </button>
                        </div>
                    </div>

                    {}
                    <div style={{ flex: '1 1 320px', minWidth: '280px' }}>
                        {verifyResult ? (
                            <div className={`result-card ${verifyResult.isValid ? 'success' : 'failure'}`}>
                                <div className="result-icon">{verifyResult.isValid ? CheckIcon : XIcon}</div>
                                <h3>{verifyResult.isValid ? 'Accepted' : 'Rejected'}</h3>
                                <p>{verifyResult.message}</p>
                                <div className="result-details">
                                    <span className="detail-label">Threshold:</span>
                                    <span className="detail-value">{verifyResult.threshold}</span>
                                </div>
                            </div>
                        ) : (
                            <div className="placeholder-card">
                                <p>Verification result will appear here.</p>
                            </div>
                        )}

                        <div style={{ ...stepStyle, marginTop: '20px', marginBottom: 0 }}>
                            <h3 style={{ marginTop: 0 }}>Trusted authorities</h3>
                            <p className="hint" style={{ marginTop: 0 }}>
                                Only records signed by a listed authority verify. Revoke one, then watch step 3 flip.
                            </p>
                            {authorities.length === 0 && <p className="hint">No authorities trusted.</p>}
                            {authorities.map((a) => (
                                <div key={a.fingerprint} style={authorityRow}>
                                    <div style={{ overflow: 'hidden' }}>
                                        <strong>{a.authorityId}</strong>
                                        <div><code>{short(a.fingerprint, 18)}</code></div>
                                    </div>
                                    <button
                                        className="secondary-btn small-btn"
                                        disabled={busy === 'authorities'}
                                        onClick={() => revoke(a.fingerprint)}
                                    >
                                        Revoke
                                    </button>
                                </div>
                            ))}
                            {record && !issuerTrusted && (
                                <button
                                    className="secondary-btn small-btn"
                                    style={{ marginTop: '12px' }}
                                    disabled={busy === 'authorities'}
                                    onClick={retrust}
                                >
                                    Re-trust &ldquo;{record.issuerId}&rdquo;
                                </button>
                            )}
                        </div>
                    </div>
                </div>

                {error && (
                    <div className="error-message">
                        <strong>Error:</strong> {typeof error === 'object' ? JSON.stringify(error) : error}
                    </div>
                )}
            </div>
        </div>
    );
};

export default SignedDemo;
