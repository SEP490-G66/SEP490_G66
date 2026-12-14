import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import Card from "@/components/ui/Card";
import { confirmEmailChange } from "@/services/profileService";
import { getSessionRole } from "@/services/sessionStore";
import { CONFIRM_EMAIL_TEXT as T } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";

const RESULT_TEXT = { invalid: T.INVALID, taken: T.TAKEN, failed: T.FAILED };

// Opened from the link sent to a new email (UC-08): the email changes only now, signed in or not
const ConfirmEmailPage = () => {
    const [params] = useSearchParams();
    const userId = params.get("userId");
    const email = params.get("email");
    const code = params.get("code");
    const complete = Boolean(userId && email && code);
    const [result, setResult] = useState(null);
    const sent = useRef(false);

    useEffect(() => {
        // The code works once: StrictMode must not send it twice
        if (!complete || sent.current) return;
        sent.current = true;
        confirmEmailChange({ userId, email, code }).then(setResult);
    }, [complete, userId, email, code]);

    const state = !complete ? { loading: false, success: false, reason: "invalid" } : result ? { loading: false, ...result } : { loading: true };

    const signedIn = Boolean(getSessionRole());

    return (
        <section className="auth-page">
            <Card variant="auth" className="w-full max-w-md">
                <h1 className="auth-title">{T.TITLE}</h1>
                <p className="auth-subtitle" role="status">
                    {state.loading ? T.WORKING : state.success ? T.DONE : RESULT_TEXT[state.reason]}
                </p>
                {!state.loading && (
                    <Link to={signedIn ? ROUTES.PROFILE : ROUTES.SIGN_IN} className="btn btn-primary btn-lg w-full">
                        {signedIn ? T.TO_PROFILE : T.TO_LOGIN}
                    </Link>
                )}
            </Card>
        </section>
    );
};

export default ConfirmEmailPage;
